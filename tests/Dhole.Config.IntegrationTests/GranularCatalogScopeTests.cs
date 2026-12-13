using System.Reflection;
using Dhole.Config.Api.Endpoints;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class GranularCatalogScopeTests
{
    [TestMethod]
    public void Catalog_scope_names_are_unique_and_namespaced()
    {
        var type = typeof(CatalogGroupEndpoints).Assembly.GetType("Dhole.Config.Api.Authorization.GranularCatalogScopeNames")!;
        var scopes = type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => (string)field.GetRawConstantValue()!).ToArray();
        Assert.HasCount(19, scopes);
        Assert.HasCount(19, scopes.Distinct(StringComparer.Ordinal).ToArray());
        CollectionAssert.Contains(scopes, "dhole.config.catalog-items.select");
        CollectionAssert.Contains(scopes, "dhole.config.catalog-items.realtime-access");
        Assert.IsTrue(scopes.All(scope => scope.StartsWith("dhole.config.catalog-", StringComparison.Ordinal)));
    }
}
