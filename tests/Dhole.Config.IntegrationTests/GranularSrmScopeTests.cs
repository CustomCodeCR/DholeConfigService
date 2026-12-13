using CustomCodeFramework.Cqrs.Dispatching;
using Dhole.Config.Api.Endpoints;
using Dhole.Config.Application.Abstractions.Repositories;
using Dhole.Config.Persistence.DbContexts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class GranularSrmScopeTests
{
    [TestMethod]
    public async Task SpecializedSrmEndpointsUseIndependentPolicies()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddHttpClient();
        builder.Services.AddMemoryCache();
        builder.Services.AddScoped<IQueryDispatcher>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<ICommandDispatcher>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<ICatalogGroupRepository>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<ICatalogItemRepository>(_ => throw new InvalidOperationException());
        builder.Services.AddScoped<ServiceDbContext>(_ => throw new InvalidOperationException());
        await using var app = builder.Build();
        app.MapSrmCatalogEndpoints();
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().ToArray();
        foreach (var (method, path, scope) in new[] {
            ("GET", "/supplier-types", "dhole.config.srm.supplier-types.view"),
            ("GET", "/legacy-partners", "dhole.config.srm.legacy-partners.view"),
            ("POST", "/legacy-partners/{source}/{legacyId:guid}/import", "dhole.config.srm.legacy-partners.import"),
            ("GET", "/hacienda/lookup", "dhole.config.srm.hacienda.lookup"),
            ("GET", "/suppliers/{supplierId:guid}/followups", "dhole.config.srm.supplier-followups.view"),
            ("POST", "/suppliers/{supplierId:guid}/followups", "dhole.config.srm.supplier-followups.create"),
            ("GET", "/suppliers/{supplierId:guid}/routes", "dhole.config.srm.supplier-routes.view"),
            ("POST", "/suppliers/{supplierId:guid}/routes", "dhole.config.srm.supplier-routes.create"),
            ("PUT", "/suppliers/{supplierId:guid}/routes/{routeId:guid}", "dhole.config.srm.supplier-routes.edit"),
            ("DELETE", "/suppliers/{supplierId:guid}/routes/{routeId:guid}", "dhole.config.srm.supplier-routes.delete"),
            ("GET", "/suppliers", "dhole.config.srm.suppliers.view"),
            ("POST", "/suppliers", "dhole.config.srm.suppliers.create"),
            ("PUT", "/suppliers/{supplierId:guid}", "dhole.config.srm.suppliers.edit"),
            ("DELETE", "/suppliers/{supplierId:guid}", "dhole.config.srm.suppliers.delete"),
            ("GET", "/suppliers/{supplierId:guid}/bank-accounts", "dhole.config.srm.supplier-bank-accounts.view"),
            ("PUT", "/suppliers/{supplierId:guid}/bank-accounts", "dhole.config.srm.supplier-bank-accounts.edit"),
            ("GET", "/evaluations", "dhole.config.srm.evaluations.view"),
            ("POST", "/evaluations", "dhole.config.srm.evaluations.create"),
            ("GET", "/contracts", "dhole.config.srm.contracts.view"),
            ("POST", "/contracts", "dhole.config.srm.contracts.create"),
            ("GET", "/pricing-suppliers", "dhole.config.srm.pricing-suppliers.view"),
            ("GET", "/pricing-supplier-coverage", "dhole.config.srm.pricing-supplier-coverage.view"),
            ("GET", "/operations-road-supplier-coverage", "dhole.config.srm.operations-road-supplier-coverage.view")
        })
        {
            var endpoint = endpoints.Single(e => e.RoutePattern.RawText == "/api/config/srm" + path
                && e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));
            CollectionAssert.AreEquivalent(new[] { "Scope:" + scope },
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(x => x.Policy).Where(x => x is not null).ToArray());
            Assert.IsNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        }
    }
}
