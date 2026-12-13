using System.Text.Json;
using System.Text.Json.Serialization;
using Dhole.Config.Api.Authorization;
using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;

namespace Dhole.Config.Api.Endpoints;

/// <summary>Approved read-only profile metadata; never provides customer data
/// or infers legal requirements from a country or a transshipment.</summary>
public static class OperationsDestinationProfileEndpoints
{
    public sealed record Selection(string CountryCode, string Kind);
    public sealed record ResolveRequest(Selection[] Selections);
    public sealed record Template(string CountryCode, string Kind, int Version, bool Approved, string[] Fields);
    public sealed record Profile(Guid Id, Template Template);
    public sealed record Resolution(string CountryCode, string Kind, string State, Guid? ProfileId,
        int? Version, string[] Fields);
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
        { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };

    public static IEndpointRouteBuilder MapOperationsDestinationProfileEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/config/operations/destination-profiles/resolve", async (
            ResolveRequest input, HttpContext http, ServiceDbContext db, CancellationToken ct) =>
        {
            var scopes = http.User.Claims.Where(c => c.Type is "scope" or "scp" or "scopes")
                .SelectMany(c => c.Value.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!scopes.Contains("operations.case.read") || !scopes.Contains(GranularOperationsConfigScopeNames.DestinationProfilesResolve))
                return Results.StatusCode(403);
            if (input.Selections is null || input.Selections.Length is < 1 or > 20 ||
                input.Selections.Any(x => x is null || !ValidSelection(x)) ||
                input.Selections.Distinct().Count() != input.Selections.Length)
                return Results.BadRequest(new { code = "OPERATIONS_DESTINATION_PROFILE_SELECTION_INVALID" });
            if (input.Selections.Any(x => !scopes.Contains("operations.destination.all") &&
                !((x.CountryCode is "PA" or "CR" or "US") &&
                    scopes.Contains("operations.destination." + x.CountryCode.ToLowerInvariant()))))
                return Results.StatusCode(403);

            var rows = await db.CatalogItems.AsNoTracking().Where(i => i.IsActive && !i.IsDeleted &&
                i.CatalogGroup.IsActive && !i.CatalogGroup.IsDeleted && i.CatalogGroup.Slug == "operations-destination-profiles")
                .OrderBy(i => i.Id).Take(201).Select(i => new { i.Id, i.MetadataJson }).ToArrayAsync(ct);
            if (rows.Length > 200) return Results.Conflict(new { code = "OPERATIONS_DESTINATION_PROFILE_LIMIT" });
            var profiles = new List<Profile>();
            foreach (var row in rows)
            {
                var profile = Parse(row.Id, row.MetadataJson);
                if (profile is null) return Results.Conflict(new { code = "OPERATIONS_DESTINATION_PROFILE_INVALID" });
                profiles.Add(profile);
            }
            http.Response.Headers.CacheControl = "private, no-store";
            return Results.Ok(input.Selections.Select(x => Resolve(x, profiles)));
        }).RequireAuthorization().RequireScope(GranularOperationsConfigScopeNames.DestinationProfilesResolve);
        return app;
    }

    private static bool ValidSelection(Selection x) =>
        x.CountryCode is { Length: 2 } && x.CountryCode.All(c => c is >= 'A' and <= 'Z') &&
        x.Kind is "FINAL" or "ENTRY_TRANSFER";

    public static Profile? Parse(Guid id, string? json)
    {
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(json) || json.Length > 16000) return null;
        try
        {
            var t = JsonSerializer.Deserialize<Template>(json, Options);
            if (t is null || !ValidSelection(new(t.CountryCode, t.Kind)) || t.Version < 1 ||
                t.Fields is null || t.Fields.Length > 50 ||
                t.Fields.Any(f => f is null || f.Length is < 1 or > 60 ||
                    !f.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_')) ||
                t.Fields.Distinct(StringComparer.Ordinal).Count() != t.Fields.Length) return null;
            return new(id, t);
        }
        catch (JsonException) { return null; }
    }

    public static Resolution Resolve(Selection selection, IEnumerable<Profile> profiles)
    {
        var matches = profiles.Where(p => p.Template.Approved &&
            p.Template.CountryCode == selection.CountryCode && p.Template.Kind == selection.Kind).ToArray();
        return matches.Length switch
        {
            0 => new(selection.CountryCode, selection.Kind, "PENDING_APPROVAL", null, null, []),
            1 => new(selection.CountryCode, selection.Kind, "APPROVED_METADATA", matches[0].Id,
                matches[0].Template.Version, matches[0].Template.Fields),
            _ => new(selection.CountryCode, selection.Kind, "CONFIGURATION_CONFLICT", null, null, [])
        };
    }
}
