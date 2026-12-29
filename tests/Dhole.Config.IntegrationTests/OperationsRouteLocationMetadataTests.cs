using Dhole.Config.Api.Endpoints;
using Dhole.Config.Api.Geography;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class OperationsRouteLocationMetadataTests
{
    [TestMethod]
    public void VietnameseLocationAliasesNormalizeWithoutMatchingTheAirport()
    {
        Assert.AreEqual("HOCHIMINH", GeographicCatalog.Key(" Hồ Chí Minh "));
        Assert.AreEqual("THANHPHOHOCHIMINH", GeographicCatalog.Key("Thành phố Hồ Chí Minh"));
        Assert.AreEqual(GeographicCatalog.Key("Saigon"), GeographicCatalog.Key("Sài Gòn"));
        Assert.AreEqual("VNSGN", GeographicCatalog.Key("vn sgn"));
        Assert.AreNotEqual(GeographicCatalog.Key("Ho Chi Minh City"), GeographicCatalog.Key("Tan Son Nhat Airport"));
    }

    [TestMethod]
    public void HistoricalReferenceRecoversOnlyUniqueActiveCatalogIdentity()
    {
        var oldId = Guid.NewGuid();
        var canonical = Guid.NewGuid();
        var anchor = new OperationsRouteLocationEndpoints.RouteAnchor(oldId, "poe", "Balboa, Panamá", "PA");
        var location = new OperationsRouteLocationEndpoints.Location(canonical, "Balboa, Panama", "PA", "CY");
        var candidate = new OperationsRouteLocationEndpoints.Candidate("poe", "Balboa, Panama", null, location);
        var recovered = OperationsRouteLocationEndpoints.Recover(anchor, [candidate]);
        Assert.IsNotNull(recovered);
        Assert.AreEqual(oldId, recovered.Id);
        Assert.AreEqual(canonical, recovered.CanonicalId);
        Assert.IsNull(OperationsRouteLocationEndpoints.Recover(anchor, [candidate with { Role = "pol" }]));
        Assert.IsNull(OperationsRouteLocationEndpoints.Recover(anchor, [candidate, candidate with { Location = location with { Id = Guid.NewGuid() } }]));
        Assert.IsNull(OperationsRouteLocationEndpoints.Recover(anchor, [candidate with { Location = location with { CountryCode = "CR" } }]));
    }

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
