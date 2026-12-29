using System.Globalization;
using System.Text;
using CustomCodeFramework.Redis.Abstractions;
using CustomCodeFramework.Redis.Caching;
using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

namespace Dhole.Config.Api.Geography;

public sealed record GeographicPlace(string Source, string Name, string Country, string Kind, string[] Aliases,
    string? Region = null, string? Code = null, string? Iso3 = null, decimal? Latitude = null, decimal? Longitude = null,
    string? Iata = null)
{
    public string? TerminalType => Kind switch
    {
        "PORT" => "CY",
        "AIRPORT" => "APT",
        "CITY" or "LAND" => "SD",
        _ => null
    };
}

public sealed class GeographicCatalog(ServiceDbContext db, ICacheService cache, GeographicSync sync)
{
    public sealed record Match(Guid Id, string Data);
    public sealed record Lookup(Match[] Matches, bool SourceUnavailable = false);

    internal static string Key(string? value) => string.Concat((value ?? "").Normalize(NormalizationForm.FormKD)
        .EnumerateRunes().Where(Rune.IsLetterOrDigit).Select(Rune.ToUpperInvariant));

    internal static bool CountryCode(string value) => value is { Length: 2 } && value.All(c => c is >= 'A' and <= 'Z');

    internal async Task<Match?> ByIdAsync(Guid id, CancellationToken ct)
    {
        var key = $"config:geo:1:id:{id:D}";
        try { if (await cache.GetAsync<Match>(key, ct) is { } cached) return cached; }
        catch (RedisException) { }

        var match = await db.Database.SqlQuery<Match>($"""
            SELECT id AS "Id", data::text AS "Data" FROM config.global_locations WHERE id = {id}
            """).SingleOrDefaultAsync(ct);
        if (match is not null)
        {
            try { await cache.SetAsync(key, match, CacheEntryOptions.Default(TimeSpan.FromMinutes(5)), ct); }
            catch (RedisException) { }
        }
        return match;
    }

    private static readonly Dictionary<string, string> Iso3 = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
        .Select(c => new RegionInfo(c.Name)).DistinctBy(r => r.ThreeLetterISORegionName)
        .ToDictionary(r => r.ThreeLetterISORegionName, r => r.TwoLetterISORegionName);

    internal async Task<string> CountryAsync(string key, CancellationToken ct)
    {
        if (CountryCode(key)) return key;
        var matches = await db.Database.SqlQuery<string>($"""
            SELECT country AS "Value" FROM config.global_locations WHERE kind = 'COUNTRY'
                AND (codes @> ARRAY[{key}] OR names @> ARRAY[{key}])
            LIMIT 2
            """).ToArrayAsync(ct);
        return matches is [var country] ? country : Iso3.GetValueOrDefault(key, key);
    }

    internal async Task<Lookup> FindAsync(string? country, string? code, string? label, string? terminal, CancellationToken ct)
    {
        var countryKey = Key(country);
        var name = Key(label);
        var locationCode = Key(code);
        if (name.Length == 0 && locationCode.Length == 0) return new([]);
        if (countryKey.Length == 0 && locationCode.Length == 5 && CountryCode(locationCode[..2]))
            countryKey = locationCode[..2];

        var revision = await RevisionAsync();
        var cacheKey = CacheKey(revision);
        try
        {
            if (await cache.GetAsync<Match[]>(cacheKey, ct) is { Length: > 0 } cached) return new(cached);
        }
        catch (RedisException) { }

        var matches = await FindLocalAsync();
        var unavailable = false;
        if (matches.Length == 0)
        {
            if (locationCode.Length == 5 || terminal is "APT" or "CY" || countryKey.Length == 0)
                unavailable = !await sync.RefreshAsync("unlocode", ct);
            if (CountryCode(countryKey) && terminal is (null or "SD"))
                unavailable = !await sync.RefreshAsync(countryKey, ct) || unavailable;
            if (countryKey.Length == 0 && terminal is (null or "SD"))
                unavailable = !await sync.RefreshAsync("cities500", ct) || unavailable;
            revision = await RevisionAsync();
            cacheKey = CacheKey(revision);
            matches = await FindLocalAsync();
        }
        if (matches.Length > 0)
        {
            try { await cache.SetAsync(cacheKey, matches, CacheEntryOptions.Default(TimeSpan.FromMinutes(5)), ct); }
            catch (RedisException) { }
        }
        return new(matches, matches.Length == 0 && unavailable);

        string CacheKey(long version) => $"config:geo:2:{version}:{countryKey}:{terminal}:{locationCode}:{name}";

        Task<long> RevisionAsync() => db.Database.SqlQueryRaw<long>("""
            SELECT coalesce((extract(epoch FROM max(succeeded_at)) * 1000000)::bigint, 0) AS "Value"
            FROM config.global_location_sync
            """).SingleAsync(ct);

        async Task<Match[]> FindLocalAsync()
        {
            var exact = await QueryAsync();
            if (exact.Length > 0 || terminal != "CY" || countryKey.Length != 2 || locationCode.Length > 0 || name.Length == 0)
                return exact;

            return await FindPortsByCityAsync(db, countryKey, name, ct);
        }

        Task<Match[]> QueryAsync() => db.Database.SqlQuery<Match>($"""
            SELECT id AS "Id", data::text AS "Data" FROM config.global_locations
            WHERE ({countryKey} = '' OR country = {countryKey})
              AND ({terminal ?? ""} <> '' OR NOT (data->>'Source' LIKE 'unlocode:port:%'))
              AND kind = ANY({terminal switch
              {
                  "CY" => new[] { "PORT" },
                  "APT" => new[] { "AIRPORT" },
                  "SD" => new[] { "CITY", "LAND" },
                  _ => new[] { "CITY", "LAND", "PORT", "AIRPORT" }
              }})
              AND (({locationCode} <> '' AND codes @> ARRAY[{locationCode}])
                OR ({locationCode} = '' AND {name} <> '' AND names @> ARRAY[{name}]))
            LIMIT 2
            """).ToArrayAsync(ct);
    }
    // An exact city alias identifies a maritime port only through a shared UN/LOCODE.
    internal static Task<Match[]> FindPortsByCityAsync(ServiceDbContext db, string country, string name, CancellationToken ct) =>
        db.Database.SqlQuery<Match>($"""
            SELECT port.id AS "Id", port.data::text AS "Data"
            FROM config.global_locations AS port
            WHERE port.country = {country} AND port.kind = 'PORT'
              AND EXISTS (
                SELECT 1 FROM config.global_locations AS city
                CROSS JOIN LATERAL unnest(city.codes) AS code(value)
                WHERE city.country = port.country AND city.kind = 'CITY'
                  AND city.names @> ARRAY[{name}]
                  AND length(code.value) = 5 AND left(code.value, 2) = city.country
                  AND port.codes @> ARRAY[code.value]
              )
            LIMIT 2
            """).ToArrayAsync(ct);

}
