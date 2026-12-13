using Dhole.Config.Api.Endpoints;
using Dhole.Config.Persistence.DbContexts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class GranularOperationsConfigScopeTests
{
    [TestMethod]
    public async Task OperationsConfigurationRoutesUseDistinctPolicies()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddScoped<ServiceDbContext>(_ => throw new InvalidOperationException());
        await using var app = builder.Build();
        app.MapOperationsDestinationProfileEndpoints();
        app.MapOperationsRouteLocationEndpoints();
        app.MapOperationsTransitionRuleEndpoints();
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().ToArray();
        foreach (var (method, path, scope) in new[] {
            ("POST", "/api/config/operations/destination-profiles/resolve", "dhole.config.operations.destination-profiles.resolve"),
            ("POST", "/api/config/operations/route-locations/resolve", "dhole.config.operations.route-locations.resolve"),
            ("GET", "/api/config/operations/transition-rules", "dhole.config.operations.transition-rules.view")
        })
        {
            var endpoint = endpoints.Single(e => e.RoutePattern.RawText == path &&
                e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));
            CollectionAssert.AreEquivalent(new[] { "Scope:" + scope },
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(x => x.Policy).Where(x => x is not null).ToArray());
            Assert.IsNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        }
    }
}
