using Dhole.Config.Api.Authorization;
using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;

namespace Dhole.Config.Api.Endpoints;

/// <summary>Fresh, bounded read of approved-candidate catalog rows. Generic
/// Config catalog administration remains the source of write permissions.
/// Rule metadata must contain only configuration, never customer/cost data.</summary>
public static class OperationsTransitionRuleEndpoints
{
    public static IEndpointRouteBuilder MapOperationsTransitionRuleEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/config/operations/transition-rules", async (
            HttpContext http, ServiceDbContext db, CancellationToken ct) =>
        {
            var scopes = http.User.Claims.Where(c => c.Type is "scope" or "scp" or "scopes")
                .SelectMany(c => c.Value.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!scopes.Contains("operations.case.read") || !scopes.Contains(GranularOperationsConfigScopeNames.TransitionRulesView))
                return Results.StatusCode(403);
            var rows = await db.CatalogItems.AsNoTracking()
                .Where(i => !i.IsDeleted && i.IsActive && !i.CatalogGroup.IsDeleted &&
                    i.CatalogGroup.IsActive && i.CatalogGroup.Slug == "operations-transition-rules")
                .OrderBy(i => i.Id).Take(201)
                .Select(i => new { i.Id, i.MetadataJson }).ToArrayAsync(ct);
            if (rows.Length > 200) return Results.Conflict(new { code = "OPERATIONS_TRANSITION_RULE_LIMIT" });
            http.Response.Headers.CacheControl = "private, no-store";
            return Results.Ok(rows);
        }).RequireAuthorization().RequireScope(GranularOperationsConfigScopeNames.TransitionRulesView);
        return app;
    }
}
