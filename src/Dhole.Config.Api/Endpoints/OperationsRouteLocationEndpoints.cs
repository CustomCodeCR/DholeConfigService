using System.Text.Json;
using System.Globalization;
using System.Text;
using Dhole.Config.Api.Authorization;
using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;

namespace Dhole.Config.Api.Endpoints;

/// <summary>Resolves explicit route catalog identities. Never derives a country
/// from the display label or accepts an arbitrary client country code.</summary>
public static class OperationsRouteLocationEndpoints
{
    public sealed record RouteAnchor(Guid Id, string Role, string Label, string? CountryCode = null);
    public sealed record ResolveRequest(Guid[] Ids, RouteAnchor[]? Anchors = null);
    public sealed record Location(Guid Id, string Label, string CountryCode, string TerminalType, Guid? CanonicalId = null);
    public sealed record Candidate(string Role, string Label, string? Value, Location Location);

    // Exact normalized labels identify a previously saved place, not its country.
    // Country and terminal always come from active catalog metadata; ambiguous matches fail closed.
    private static string Normalize(string value) => string.Concat(value.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c)))
        .ToUpperInvariant();
    public static Location? Recover(RouteAnchor anchor, IEnumerable<Candidate> candidates)
    {
        if (string.IsNullOrWhiteSpace(anchor.Label) || anchor.Label.Length > 250 || anchor.Role is not ("pol" or "poe" or "pod"))
            return null;
        var label = Normalize(anchor.Label);
        if (label.Length == 0) return null;
        var matches = candidates.Where(c => c.Role == anchor.Role &&
            (Normalize(c.Label) == label || c.Value is not null && Normalize(c.Value) == label) &&
            (anchor.CountryCode is null || c.Location.CountryCode == anchor.CountryCode))
            .Select(c => c.Location).DistinctBy(c => c.Id).ToArray();
        return matches.Length == 1 ? matches[0] with { Id = anchor.Id, CanonicalId = matches[0].Id } : null;
    }

    public static IEndpointRouteBuilder MapOperationsRouteLocationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/config/operations/route-locations/resolve", async (
            ResolveRequest input, HttpContext http, ServiceDbContext db, CancellationToken ct) =>
        {
            var scopes = http.User.Claims.Where(c => c.Type is "scope" or "scp" or "scopes")
                .SelectMany(c => c.Value.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!scopes.Contains("operations.case.read") || !scopes.Contains(GranularOperationsConfigScopeNames.RouteLocationsResolve))
                return Results.StatusCode(403);
            if (input.Ids is null || input.Ids.Length is < 1 or > 41 ||
                input.Ids.Contains(Guid.Empty) || input.Ids.Distinct().Count() != input.Ids.Length ||
                input.Anchors is { } anchors && (anchors.Length > 3 || anchors.Any(a => a is null || !input.Ids.Contains(a.Id) ||
                    a.Role is not ("pol" or "poe" or "pod") || string.IsNullOrWhiteSpace(a.Label) || a.Label.Length > 250) ||
                    anchors.Select(a => a.Id).Distinct().Count() != anchors.Length))
                return Results.BadRequest(new { code = "OPERATIONS_ROUTE_IDS_INVALID" });

            var active = db.CatalogItems.AsNoTracking().Where(i =>
                i.IsActive && !i.IsDeleted &&
                i.CatalogGroup.IsActive && !i.CatalogGroup.IsDeleted &&
                (i.CatalogGroup.Slug == "pol" || i.CatalogGroup.Slug == "poe" || i.CatalogGroup.Slug == "pod"))
                ;
            var rows = await active.Where(i => input.Ids.Contains(i.Id))
                .Select(i => new { i.Id, i.Name, i.MetadataJson }).ToArrayAsync(ct);
            var locations = rows.Select(r => ReadLocation(r.Id, r.Name, r.MetadataJson)).OfType<Location>().ToList();
            var unresolved = input.Ids.Where(id => locations.All(l => l.Id != id)).ToArray();
            if (unresolved.Length > 0 && input.Anchors is { Length: > 0 })
            {
                var hints = input.Anchors.Where(a => unresolved.Contains(a.Id)).ToArray();
                var roles = hints.Select(a => a.Role).Distinct().ToArray();
                var alternatives = await active.Where(i => roles.Contains(i.CatalogGroup.Slug))
                    .Select(i => new { i.Id, i.Name, i.Value, i.MetadataJson, Role = i.CatalogGroup.Slug }).ToArrayAsync(ct);
                var candidates = alternatives.Select(r => (r, location: ReadLocation(r.Id, r.Name, r.MetadataJson)))
                    .Where(x => x.location is not null)
                    .Select(x => new Candidate(x.r.Role, x.r.Name, x.r.Value, x.location!)).ToArray();
                foreach (var hint in hints)
                    if (Recover(hint, candidates) is { } recovered) locations.Add(recovered);
            }
            if (locations.Count != input.Ids.Length)
                return Results.Conflict(new { code = "OPERATIONS_ROUTE_LOCATION_UNVERIFIED",
                    unresolvedIds = input.Ids.Where(id => locations.All(l => l.Id != id)).ToArray() });
            http.Response.Headers.CacheControl = "private, no-store";
            return Results.Ok(locations);
        }).RequireAuthorization().RequireScope(GranularOperationsConfigScopeNames.RouteLocationsResolve);
        return app;
    }

    public static Location? ReadLocation(Guid id, string label, string? metadataJson)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(label) || label.Length > 250 ||
            string.IsNullOrWhiteSpace(metadataJson)) return null;
        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            var root = document.RootElement;
            string? Value(string name) => root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()?.Trim().ToUpperInvariant() : null;
            var country = Value("countryCode");
            var terminal = Value("terminalType");
            if (country is null || country.Length != 2 || !country.All(c => c is >= 'A' and <= 'Z') ||
                terminal is not ("CY" or "SD" or "APT")) return null;
            // Country comes exclusively from the active route catalog metadata.
            return new(id, label, country, terminal);
        }
        catch (JsonException) { return null; }
    }
}
