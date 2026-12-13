using System.Text.Json;
using Dhole.Config.Api.Authorization;
using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;

namespace Dhole.Config.Api.Endpoints;

/// <summary>Resolves explicit route catalog identities. Never derives a country
/// from the display label or accepts an arbitrary client country code.</summary>
public static class OperationsRouteLocationEndpoints
{
    public sealed record ResolveRequest(Guid[] Ids);
    public sealed record Location(Guid Id, string Label, string CountryCode, string TerminalType);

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
                input.Ids.Contains(Guid.Empty) || input.Ids.Distinct().Count() != input.Ids.Length)
                return Results.BadRequest(new { code = "OPERATIONS_ROUTE_IDS_INVALID" });

            var rows = await db.CatalogItems.AsNoTracking().Where(i =>
                input.Ids.Contains(i.Id) && i.IsActive && !i.IsDeleted &&
                i.CatalogGroup.IsActive && !i.CatalogGroup.IsDeleted &&
                (i.CatalogGroup.Slug == "pol" || i.CatalogGroup.Slug == "poe" || i.CatalogGroup.Slug == "pod"))
                .Select(i => new { i.Id, i.Name, i.MetadataJson }).ToArrayAsync(ct);
            var locations = new List<Location>();
            foreach (var row in rows)
            {
                var location = ReadLocation(row.Id, row.Name, row.MetadataJson);
                if (location is null) return Results.Conflict(new { code = "OPERATIONS_ROUTE_LOCATION_UNVERIFIED" });
                locations.Add(location);
            }
            if (locations.Count != input.Ids.Length)
                return Results.Conflict(new { code = "OPERATIONS_ROUTE_LOCATION_UNVERIFIED" });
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
