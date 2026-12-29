using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualBasic.FileIO;
using Npgsql;

namespace Dhole.Config.Api.Geography;

public sealed class GeographicSync(IServiceScopeFactory scopes, IHttpClientFactory clients,
    ILogger<GeographicSync> logger, IHostApplicationLifetime lifetime) : BackgroundService
{
    private const string GeoNames = "https://download.geonames.org/export/dump/";
    private const string Unlocode = "https://raw.githubusercontent.com/datasets/un-locode/main/data/code-list.csv";

    private const string CountryPattern = "^[A-Z]{2}$";
    private readonly ConcurrentDictionary<string, Lazy<Task<bool>>> active = new();
    private readonly ConcurrentDictionary<string, bool> failures = new();
    private readonly SemaphoreSlim downloads = new(2);
    private CancellationToken serviceStopping;
    private long lastSuccessTicks;
    private long lastScheduleTicks;

    public sealed record SyncState(DateTime? SucceededAt, DateTime? LastModified, string? Etag);

    internal object Status()
    {
        var degraded = failures.Keys.Order().ToArray();
        var succeeded = Interlocked.Read(ref lastSuccessTicks);
        return new
        {
            status = degraded.Length > 0 ? "Degraded" : succeeded == 0 ? "Pending" : "Healthy",
            lastSucceededAtUtc = UtcDate(succeeded),
            lastScheduleSucceededAtUtc = UtcDate(Interlocked.Read(ref lastScheduleTicks)),
            failedOperations = degraded
        };
    }

    private static DateTime? UtcDate(long ticks) => ticks == 0 ? null : new(ticks, DateTimeKind.Utc);

    internal static Task<string[]> DueCountriesAsync(ServiceDbContext db, CancellationToken ct) =>
        db.Database.SqlQuery<string>($"""
            SELECT feed AS "Value" FROM config.global_location_sync
            WHERE feed ~ {CountryPattern} AND succeeded_at < now() - interval '1 day'
            ORDER BY attempted_at LIMIT 5
            """).ToArrayAsync(ct);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        serviceStopping = ct;
        while (!ct.IsCancellationRequested)
        {
            foreach (var feed in new[] { "countries", "unlocode", "regions", "cities500" })
                await RefreshAsync(feed, ct, background: true);

            var countries = await RunOperationAsync("schedule", async () =>
            {
                using var scope = scopes.CreateScope();
                var due = await DueCountriesAsync(scope.ServiceProvider.GetRequiredService<ServiceDbContext>(), ct);
                Interlocked.Exchange(ref lastScheduleTicks, DateTime.UtcNow.Ticks);
                return due;
            }, Array.Empty<string>(), ct);
            foreach (var country in countries) await RefreshAsync(country, ct, background: true);
            await Task.Delay(TimeSpan.FromMinutes(5), ct);
        }
    }

    internal async Task<bool> RefreshAsync(string feed, CancellationToken ct, bool background = false)
    {
        ct.ThrowIfCancellationRequested();
        var work = active.GetOrAdd(feed, key => new(() => RunAsync(key)));
        try { return await work.Value.WaitAsync(background ? Timeout.InfiniteTimeSpan : TimeSpan.FromSeconds(3), ct); }
        catch (TimeoutException) { return false; }
    }

    private async Task<bool> RunAsync(string feed)
    {
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(serviceStopping, lifetime.ApplicationStopping);
        var ct = stopping.Token;
        try
        {
            await downloads.WaitAsync(ct);
            try
            {
                var attemptedAt = DateTime.UtcNow;
                return await RunOperationAsync<bool>("feed:" + feed, () => ImportAsync(feed, attemptedAt, ct), false, ct);
            }
            finally { downloads.Release(); }
        }
        finally { active.TryRemove(feed, out _); }
    }

    private async Task<T> RunOperationAsync<T>(string operation, Func<Task<T>> run, T fallback, CancellationToken ct)
    {
        if (failures.TryGetValue(operation, out var blocked) && blocked) return fallback;
        for (var attempt = 1; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var result = await run();
                if (result is not false) failures.TryRemove(operation, out _);
                return result;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is not (OutOfMemoryException or AccessViolationException))
            {
                var transient = ex switch
                {
                    NpgsqlException db => db.IsTransient,
                    HttpRequestException http => http.StatusCode is null or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests
                        || (int)http.StatusCode >= 500,
                    TimeoutException or OperationCanceledException => true,
                    _ => false
                };
                var permanent = !transient && ex is not (HttpRequestException or IOException or InvalidDataException or MalformedLineException);
                failures[operation] = permanent;
                if (transient && attempt < 3)
                {
                    logger.LogWarning(ex, "Geographic sync {Operation} failed on attempt {Attempt}; retrying.", operation, attempt);
                    await Task.Delay(TimeSpan.FromSeconds(attempt), ct);
                    continue;
                }
                logger.LogError(ex, "Geographic sync {Operation} degraded after {Attempt} attempts; blocked until restart: {Blocked}.",
                    operation, attempt, permanent);
                return fallback;
            }
        }
    }

    private async Task<bool> ImportAsync(string feed, DateTime attemptedAt, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ServiceDbContext>();
        var state = await db.Database.SqlQuery<SyncState>($"""
            SELECT succeeded_at AS "SucceededAt", last_modified AS "LastModified", etag AS "Etag"
            FROM config.global_location_sync WHERE feed = {feed}
            """).SingleOrDefaultAsync(ct);
        if (state?.SucceededAt is { } previousSuccess && previousSuccess > attemptedAt.AddDays(-1))
        {
            if (previousSuccess.Ticks > Interlocked.Read(ref lastSuccessTicks))
                Interlocked.Exchange(ref lastSuccessTicks, previousSuccess.Ticks);
            return true;
        }

        var claimed = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO config.global_location_sync (feed, attempted_at) VALUES ({feed}, {attemptedAt})
            ON CONFLICT (feed) DO UPDATE SET attempted_at = excluded.attempted_at
            WHERE (config.global_location_sync.attempted_at < {attemptedAt.AddMinutes(-3)}
                OR config.global_location_sync.attempted_at = excluded.attempted_at)
              AND (config.global_location_sync.succeeded_at IS NULL
                OR config.global_location_sync.succeeded_at < {attemptedAt.AddDays(-1)})
            """, ct);
        if (claimed == 0) return false;

        var file = feed switch
        {
            "countries" => "countryInfo.txt",
            "regions" => "admin1CodesASCII.txt",
            _ => feed + ".zip"
        };
        using var request = new HttpRequestMessage(HttpMethod.Get, feed == "unlocode" ? Unlocode : GeoNames + file);
        request.Headers.IfModifiedSince = state?.LastModified;
        if (state?.Etag is { } etag) request.Headers.IfNoneMatch.ParseAdd(etag);
        using var client = clients.CreateClient(nameof(GeographicSync));
        using var response = await client.SendAsync(request, ct);
        var unchanged = response.StatusCode == HttpStatusCode.NotModified;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (!unchanged)
        {
            response.EnsureSuccessStatusCode();
            await using var content = await response.Content.ReadAsStreamAsync(ct);
            var rows = Read(feed, content).DistinctBy(p => p.Source).OrderBy(p => p.Source, StringComparer.Ordinal).ToArray();
            if (rows.Length < (feed == "countries" ? 200 : GeographicCatalog.CountryCode(feed) ? 1 : 1000))
                throw new InvalidDataException($"Incomplete geographic feed {feed}.");
            foreach (var batch in rows.Chunk(1000))
            {
                var json = JsonSerializer.Serialize(batch.Select(p => new
                {
                    source = p.Source,
                    country = p.Country,
                    kind = p.Kind,
                    codes = new[] { p.Code, p.Iso3, p.Iata }.Select(GeographicCatalog.Key).Where(v => v.Length > 0).Distinct(),
                    names = p.Aliases.Append(p.Name).Select(GeographicCatalog.Key).Where(v => v.Length > 0).Distinct(),
                    data = p
                }));
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO config.global_locations AS stored (id, country, kind, codes, names, data)
                    SELECT md5(source)::uuid, country, kind, codes, names, data
                    FROM jsonb_to_recordset({json}::jsonb)
                        AS x(source text, country text, kind text, codes text[], names text[], data jsonb)
                    ON CONFLICT (id) DO UPDATE SET country = excluded.country, kind = excluded.kind,
                        codes = excluded.codes, names = excluded.names, data = excluded.data
                    WHERE (stored.country, stored.kind, stored.codes, stored.names, stored.data)
                       IS DISTINCT FROM (excluded.country, excluded.kind, excluded.codes, excluded.names, excluded.data)
                    """, ct);
            }
        }

        var succeededAt = DateTime.UtcNow;
        var updated = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE config.global_location_sync SET succeeded_at = {succeededAt},
                last_modified = {response.Content.Headers.LastModified?.UtcDateTime ?? state?.LastModified},
                etag = {response.Headers.ETag?.ToString() ?? state?.Etag}
            WHERE feed = {feed} AND attempted_at = {attemptedAt}
            """, ct);
        if (updated == 0) return false;
        await transaction.CommitAsync(ct);
        Interlocked.Exchange(ref lastSuccessTicks, succeededAt.Ticks);
        logger.LogInformation("Geographic sync completed for {Feed}; unchanged: {Unchanged}.", feed, unchanged);
        return true;
    }

    private static IEnumerable<GeographicPlace> Read(string feed, Stream content)
    {
        if (feed == "unlocode") return ReadUnlocode(content);
        if (feed is "countries" or "regions") return ReadGeoNames(feed, content);
        return ReadArchive(feed, content);
    }

    private static IEnumerable<GeographicPlace> ReadArchive(string feed, Stream content)
    {
        using var archive = new ZipArchive(content, ZipArchiveMode.Read);
        var entry = archive.GetEntry(feed + ".txt") ?? throw new InvalidDataException("Missing GeoNames data.");
        if (entry.Length > 512L * 1024 * 1024) throw new InvalidDataException("GeoNames archive exceeds the import limit.");
        using var data = entry.Open();
        foreach (var place in ReadGeoNames(feed, data)) yield return place;
    }

    private static IEnumerable<GeographicPlace> ReadGeoNames(string feed, Stream content)
    {
        using var reader = new StreamReader(content);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#')) continue;
            var f = line.Split('\t');
            if (feed == "countries")
            {
                if (f.Length >= 5 && GeographicCatalog.CountryCode(f[0]) && f[1].Length == 3 && f[4].Length > 0)
                    yield return new("country:" + f[0], f[4], f[0], "COUNTRY", [], Code: f[0], Iso3: f[1]);
                continue;
            }
            if (feed == "regions")
            {
                if (f.Length >= 4 && f[0].Length > 3 && f[0][2] == '.' && GeographicCatalog.CountryCode(f[0][..2])
                    && f[1].Length is > 0 and <= 250 && long.TryParse(f[3], out _))
                    yield return new("geonames:" + f[3], f[1], f[0][..2], "REGION", [f[2]], f[0][3..], f[0]);
                continue;
            }
            if (f.Length < 19 || !long.TryParse(f[0], out _) || !GeographicCatalog.CountryCode(f[8]) ||
                f[1].Length is 0 or > 250 || GeographicCatalog.CountryCode(feed) && feed != f[8]) continue;
            var kind = f[6] == "P" && f[7] is not ("PPLH" or "PPLX" or "PPLQ" or "PPLW") ? "CITY" :
                f[7].StartsWith("ADM", StringComparison.Ordinal) && f[7].Length == 4 ? "REGION" : null;
            // First-level divisions use the canonical entry from admin1CodesASCII.
            if (kind is null || f[7] == "ADM1" || !Coordinate(f[4], 90, out var lat) || !Coordinate(f[5], 180, out var lon))
                continue;
            var aliases = f[3].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Append(f[2]).Where(a => a.Length is > 0 and <= 250 && !a.Contains("://", StringComparison.Ordinal)).Distinct().ToArray();
            var code = f[0] == "1566083" ? "VNSGN" : null;
            if (code is not null)
                aliases = aliases.Concat(["Ho Chi Minh", "Hồ Chí Minh", "Thành phố Hồ Chí Minh", "Saigon", "Sài Gòn"]).Distinct().ToArray();
            yield return new("geonames:" + f[0], f[1], f[8], kind, aliases, f[10], code, Latitude: lat, Longitude: lon);
        }
    }

    private static IEnumerable<GeographicPlace> ReadUnlocode(Stream content)
    {
        using var csv = new TextFieldParser(content) { HasFieldsEnclosedInQuotes = true };
        csv.SetDelimiters(",");
        if (csv.ReadFields() is not ["Change", "Country", "Location", "Name", "NameWoDiacritics",
            "Subdivision", "Status", "Function", "Date", "IATA", "Coordinates", "Remarks"])
            throw new InvalidDataException("Unexpected UNECE code list layout.");
        while (!csv.EndOfData)
        {
            if (csv.ReadFields() is not { Length: 12 } f || !GeographicCatalog.CountryCode(f[1]) ||
                f[2].Length != 3 || !f[2].All(char.IsAsciiLetterOrDigit) ||
                f[3].Length is 0 or > 250 || f[0] is "-" or "=" or "X" || f[6] is "" or "RQ" or "XX" or "RR")
                continue;
            var code = f[1] + f[2];
            var functions = f[7];
            var multi = functions.Contains('1') && functions.Contains('4');
            var kind = functions.Contains('1') ? "PORT" : functions.Contains('4') ? "AIRPORT" : "LAND";
            var parts = f[10].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var latitude = parts.Length == 2 ? LocodeCoordinate(parts[0], 2, 'N', 'S', 90) : null;
            var longitude = parts.Length == 2 ? LocodeCoordinate(parts[1], 3, 'E', 'W', 180) : null;
            if (multi)
            {
                // A multimodal UN/LOCODE can identify a maritime port area but does not identify a particular terminal.
                yield return new("unlocode:port:" + code, f[3] + " · Puerto " + code, f[1], "PORT", [], f[5], code,
                    Latitude: latitude, Longitude: longitude);
                if (code != "VNSGN")
                    yield return new("unlocode:" + code, f[3], f[1], "LAND", [f[4]], f[5], code,
                        Latitude: latitude, Longitude: longitude);
                continue;
            }
            yield return new("unlocode:" + code, f[3], f[1], kind, [f[4]], f[5], code,
                Latitude: latitude, Longitude: longitude, Iata: kind == "AIRPORT" && f[9].Length == 3 ? f[9] : null);
        }
    }

    private static bool Coordinate(string text, int limit, out decimal value) =>
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && Math.Abs(value) <= limit;

    private static decimal? LocodeCoordinate(string text, int digits, char positive, char negative, int limit)
    {
        if (text.Length != digits + 3 || (text[^1] != positive && text[^1] != negative) ||
            !int.TryParse(text.AsSpan(0, digits), out var deg) ||
            !int.TryParse(text.AsSpan(digits, 2), out var min) || deg < 0 || min is < 0 or >= 60)
            return null;
        var value = deg + min / 60m;
        return value > limit ? null : text[^1] == negative ? -value : value;
    }
}
