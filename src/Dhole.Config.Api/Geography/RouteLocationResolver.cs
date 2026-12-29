using System.Text.Json;
using Dhole.Config.Api.Endpoints;
using Dhole.Config.Application.Abstractions.Repositories;
using Dhole.Config.Contracts.Catalogs;
using Location = Dhole.Config.Api.Endpoints.OperationsRouteLocationEndpoints.Location;

namespace Dhole.Config.Api.Geography;

public sealed class RouteLocationResolver(ICatalogItemRepository items, GeographicCatalog geography)
{
    public sealed record Resolution(Location? Location, string? Reason = null);

    public async Task<Resolution> ResolveAsync(Guid id, string? role, string? label, string? country,
        string? code, string? terminal, CancellationToken ct)
    {
        if (id == Guid.Empty || role is not (null or "pol" or "poe" or "pod") ||
            label?.Length > 250 || country?.Length > 100 || code?.Length > 100 ||
            terminal is not (null or "CY" or "APT" or "SD")) return new(null, "LOCATION_REFERENCE_INVALID");

        var countryCode = GeographicCatalog.Key(country);
        if (countryCode.Length > 0)
        {
            countryCode = await geography.CountryAsync(countryCode, ct);
            if (!GeographicCatalog.CountryCode(countryCode)) return new(null, "LOCATION_REFERENCE_INVALID");
        }

        var item = await items.GetLookupByIdAsync(id, ct);
        if (item is not null && ValidGroup(item) && FromItem(item) is { } registered &&
            (countryCode.Length == 0 || registered.CountryCode == countryCode) &&
            (terminal is null || terminal == registered.TerminalType))
            return new(registered);

        if (await geography.ByIdAsync(id, ct) is { } exact && FromGlobal(exact) is { } known &&
            (countryCode.Length == 0 || known.CountryCode == countryCode) &&
            (terminal is null || terminal == known.TerminalType))
            return new(known);

        var name = GeographicCatalog.Key(label);
        var locationCode = GeographicCatalog.Key(code);
        if (locationCode.Length == 0 && (LooksLikeLocode(name, countryCode) ||
            terminal == "APT" && name.Length == 3 && name.All(char.IsAsciiLetter)))
            locationCode = name;
        if (name.Length == 0 && locationCode.Length == 0)
            return new(null, item is null ? "LOCATION_NOT_FOUND" : "LOCATION_REFERENCE_INVALID");

        if (role is not null)
        {
            var rows = (await items.GetActiveLookupsByGroupSlugAsync(role, ct))
                .Concat(await items.GetActiveLookupsByGroupSlugAsync("land-" + role, ct));
            var selected = rows.Select(i => (Item: i, Location: FromItem(i))).Where(r => r.Location is { } l &&
                (countryCode.Length == 0 || l.CountryCode == countryCode) && (terminal is null || terminal == l.TerminalType)).ToArray();
            var matches = selected.Where(r => locationCode.Length > 0 &&
                GeographicCatalog.Key(r.Item.Code) == locationCode).ToArray();
            if (matches.Length == 0 && !LooksLikeLocode(locationCode, countryCode) && name.Length > 0)
                matches = selected.Where(r => new[] { r.Item.Name, r.Item.Value, r.Item.Code, r.Item.Slug }
                    .Any(v => GeographicCatalog.Key(v) == name)).ToArray();
            if (matches.Length > 1) return new(null, "LOCATION_AMBIGUOUS");
            if (matches is [var legacy])
                return new(legacy.Location! with { Id = id, CanonicalId = legacy.Item.Id });
        }

        var comma = label?.LastIndexOf(',') ?? -1;
        if (label is not null && comma > 0)
        {
            var suffix = await geography.CountryAsync(GeographicCatalog.Key(label[(comma + 1)..]), ct);
            if (GeographicCatalog.CountryCode(suffix) && (countryCode.Length == 0 || countryCode == suffix))
            {
                label = label[..comma];
                countryCode = suffix;
            }
        }
        var locode = LooksLikeLocode(locationCode, countryCode);
        var iata = terminal == "APT" && locationCode.Length == 3 && locationCode.All(char.IsAsciiLetter);
        // Internal catalog codes have no meaning in the geographic sources.
        var lookup = await geography.FindAsync(countryCode, locode || iata ? locationCode : null, label, terminal, ct);
        if (lookup.Matches.Length == 0 && iata && name.Length > 0)
        {
            var byName = await geography.FindAsync(countryCode, null, label, terminal, ct);
            if (byName.Matches.Length > 0 || !lookup.SourceUnavailable) lookup = byName;
        }
        if (lookup.Matches is [var match] && FromGlobal(match) is { } location)
            return new(location with { Id = id, CanonicalId = match.Id });
        return new(null, lookup.Matches.Length > 1 ? "LOCATION_AMBIGUOUS" :
            lookup.SourceUnavailable ? "LOCATION_CATALOG_UNAVAILABLE" : "LOCATION_NOT_FOUND");
    }

    private static bool LooksLikeLocode(string code, string country) => code.Length == 5 &&
        GeographicCatalog.CountryCode(code[..2]) && (country.Length == 0 || country == code[..2]) &&
        code.All(char.IsAsciiLetterOrDigit);

    private static bool ValidGroup(CatalogItemLookupDto item) =>
        item.CatalogGroupSlug is "pol" or "poe" or "pod" or "land-pol" or "land-poe" or "land-pod";

    private static Location? FromItem(CatalogItemLookupDto item) => item.IsActive
        ? OperationsRouteLocationEndpoints.ReadLocation(item.Id, item.Name, item.MetadataJson) : null;

    private static Location? FromGlobal(GeographicCatalog.Match match) =>
        JsonSerializer.Deserialize<GeographicPlace>(match.Data) is { TerminalType: { } terminal } place
            ? new(match.Id, place.Name, place.Country, terminal, GeographicCode: place.Code ?? place.Source) : null;
}
