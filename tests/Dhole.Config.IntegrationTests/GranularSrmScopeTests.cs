using CustomCodeFramework.Cqrs.Dispatching;
using Dhole.Config.Api.Endpoints;
using Dhole.Config.Application.Abstractions.Repositories;
using Dhole.Config.Persistence.DbContexts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class GranularSrmScopeTests
{
    [TestMethod]
    [DataRow("""{"supplierTypes":["courier","airline","international-air"]}""", true)]
    [DataRow("""{"supplierTypes":["international-air"]}""", true)]
    [DataRow("""{"supplierType":"Airline"}""", true)]
    [DataRow("""{"supplierType":"Aerolínea"}""", true)]
    [DataRow("""{"supplierTypes":["road"],"supplierType":"airline"}""", false)]
    [DataRow("""{"supplierTypes":["air","courier"]}""", false)]
    [DataRow("[]", false)]
    public void ClassifiesAirlineSupplierUsingCurrentCategories(string metadata, bool expected) =>
        Assert.AreEqual(expected, SrmSupplierRouteEndpoints.IsAirlineSupplier(metadata));

    [TestMethod]
    public async Task AirlineOptionsUseTheActiveSrmSupplierIds()
    {
        var connection = Environment.GetEnvironmentVariable("CRM_CONFIG_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connection)) Assert.Inconclusive("CRM_CONFIG_TEST_POSTGRES is required.");
        await using var db = new ServiceDbContext(new DbContextOptionsBuilder<ServiceDbContext>().UseNpgsql(connection).Options);
        await db.Database.MigrateAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var groupId = await db.CatalogGroups.Where(x => x.Slug == "srm-suppliers" && !x.IsDeleted).Select(x => x.Id).SingleAsync();

        async Task<Guid> Insert(string metadata, bool active = true, bool deleted = false)
        {
            var id = Guid.NewGuid();
            var name = "QA " + id.ToString("N");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO config."CatalogItems" (
                    id, catalog_group_id, code, slug, name, metadata_json,
                    sort_order, is_system, is_active, created_at_utc, created_by, is_deleted)
                VALUES ({id}, {groupId}, {name}, {id.ToString("N")}, {name}, {metadata}::jsonb,
                    0, false, {active}, now(), 'srm-test', {deleted})
                """);
            return id;
        }

        const string airline = """{"supplierTypes":["courier","airline","international-air"],"countryCode":"DE"}""";
        var eligible = await Insert(airline);
        var inactive = await Insert(airline, active: false);
        var archived = await Insert(airline, deleted: true);
        var nonAirline = await Insert("""{"supplierTypes":["road"]}""");
        async Task<Guid[]> Read(Guid? id)
        {
            var context = new DefaultHttpContext();
            var result = await SrmSupplierRouteEndpoints.OperationsAirlines(id, db, context, CancellationToken.None);
            Assert.AreEqual("private, no-store", context.Response.Headers.CacheControl.ToString());
            return JsonSerializer.SerializeToElement(((IValueHttpResult)result).Value).EnumerateArray()
                .Select(row => row.GetProperty("SupplierId").GetGuid()).ToArray();
        }

        var ids = await Read(null);
        Assert.AreEqual(1, ids.Count(id => id == eligible));
        Assert.IsFalse(ids.Intersect([inactive, archived, nonAirline]).Any());
        CollectionAssert.AreEqual(new[] { eligible }, await Read(eligible));
        Assert.HasCount(0, await Read(inactive));
        await transaction.RollbackAsync();
    }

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
            ("GET", "/operations-airlines", "operations.case.read"),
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
