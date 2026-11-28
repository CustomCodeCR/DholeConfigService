using Dhole.Config.Api.Endpoints;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class OperationsRouteLocationMetadataTests
{
    [TestMethod]
    public void CountryAndTerminalComeFromExplicitMetadataNotLabel()
    {
        var id = Guid.NewGuid();
        var row = OperationsRouteLocationEndpoints.ReadLocation(id, "Display label, Costa Rica",
            """{"countryCode":"PA","terminalType":"CY"}""");
        Assert.IsNotNull(row);
        Assert.AreEqual(id, row.Id);
        Assert.AreEqual("PA", row.CountryCode);
        Assert.AreEqual("CY", row.TerminalType);
        Assert.IsNull(OperationsRouteLocationEndpoints.ReadLocation(id, "Balboa, Panamá", "{}"));
        Assert.IsNull(OperationsRouteLocationEndpoints.ReadLocation(id, "Balboa, Panamá", "not-json"));
        Assert.IsNull(OperationsRouteLocationEndpoints.ReadLocation(id, "Balboa, Panamá",
            """{"countryCode":"Panamá","terminalType":"CY"}"""));
        Assert.IsNull(OperationsRouteLocationEndpoints.ReadLocation(id, "Balboa, Panamá",
            """{"countryCode":"PA","terminalType":"UNKNOWN"}"""));
    }
}
