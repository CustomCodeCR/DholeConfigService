using static Dhole.Config.Api.Endpoints.OperationsDestinationProfileEndpoints;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class OperationsDestinationProfileTests
{
    [TestMethod]
    public void DraftAndOtherCountryOrKindDoNotAuthorizeProfile()
    {
        var entry = new Selection("PA", "ENTRY_TRANSFER");
        var draft = new Profile(Guid.NewGuid(), new("PA", "ENTRY_TRANSFER", 1, false, ["DISCHARGE"]));
        var final = new Profile(Guid.NewGuid(), new("PA", "FINAL", 1, true, ["FINAL_TEST"]));
        var cr = new Profile(Guid.NewGuid(), new("CR", "FINAL", 1, true, ["CR_TEST"]));
        Assert.AreEqual("PENDING_APPROVAL", Resolve(entry, [draft, final, cr]).State);
        var approved = draft with { Template = draft.Template with { Approved = true } };
        var result = Resolve(entry, [approved, final, cr]);
        Assert.AreEqual("APPROVED_METADATA", result.State);
        Assert.AreEqual(approved.Id, result.ProfileId);
        CollectionAssert.AreEqual(new[] { "DISCHARGE" }, result.Fields);
        Assert.AreEqual("CONFIGURATION_CONFLICT", Resolve(entry, [approved, approved with { Id = Guid.NewGuid() }]).State);
        Assert.AreEqual("PENDING_APPROVAL", Resolve(new("GT", "FINAL"), [approved, final, cr]).State);
    }

    [TestMethod]
    public void InvalidOrDuplicateFieldMetadataIsRejected()
    {
        Assert.IsNull(Parse(Guid.NewGuid(), """{"countryCode":"PA","kind":"FINAL","version":1,"approved":true,"fields":["X","X"]}"""));
        Assert.IsNull(Parse(Guid.NewGuid(), """{"countryCode":"PA","kind":"UNKNOWN","version":1,"approved":true,"fields":[]}"""));
        Assert.IsNull(Parse(Guid.NewGuid(), """{"countryCode":"PA","kind":"FINAL","version":1,"approved":true,"fields":[],"extra":"not-supported"}"""));
        Assert.IsNotNull(Parse(Guid.NewGuid(), """{"countryCode":"PA","kind":"FINAL","version":1,"approved":false,"fields":[]}"""));
    }
}
