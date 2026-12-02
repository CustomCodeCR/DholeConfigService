using System.Text.Json;
using Dhole.Config.Domain.Catalogs.Entities;
using Dhole.Config.Persistence.DbContexts;
using Dhole.Config.Persistence.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class ConfigAnalyticsChangeTests
{
    [TestMethod]
    public void CaptureUsesExistingOutboxAndExcludesBankRecords()
    {
        var flags = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        {
            [ConfigAnalyticsChange.EnableKey] = "true"
        }).Build();
        var options = new DbContextOptionsBuilder<ServiceDbContext>()
            .UseNpgsql("Host=localhost;Database=config_contract_test;Username=postgres;Password=unused").Options;
        using var db = new ServiceDbContext(options, flags);
        var group = CatalogGroup.Create("SRM","srm-suppliers","private-name",null,null,false,null);
        var item = CatalogItem.Create(group.Id,"SUP","sup","private-name",null,null,"{\"private\":true}",0,false,null);
        db.CatalogGroups.Add(group);
        db.CatalogItems.Add(item);
        db.SupplierRoutes.Add(new SupplierRouteRecord { Id = Guid.NewGuid(), SupplierId = item.Id });
        db.SupplierFollowups.Add(new SupplierFollowupRecord { Id = Guid.NewGuid(), SupplierId = item.Id, Details = "private-note" });
        db.SupplierRouteAudits.Add(new SupplierRouteAuditRecord { Id = Guid.NewGuid(), SupplierId = item.Id, BeforeJson = "{\"private\":true}" });
        db.SupplierBankRecords.Add(new SupplierBankRecord { SupplierId = item.Id, Ciphertext = [1,2,3] });
        var hook = typeof(ServiceDbContext).GetMethod("AddAnalyticsChanges",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        hook.Invoke(db, null);
        var messages = db.OutboxMessages.Local.ToArray();
        Assert.AreEqual(5,messages.Length);
        var kinds = new List<string>();
        foreach (var message in messages)
        {
            using var doc = JsonDocument.Parse(message.PayloadJson);
            var root = doc.RootElement;
            Assert.AreEqual(message.EventId,root.GetProperty("eventId").GetGuid());
            Assert.AreEqual("created",root.GetProperty("action").GetString());
            CollectionAssert.AreEquivalent(new[] {"eventId","sourceService","eventName","schemaVersion",
                "occurredAtUtc","entityKind","recordId","action"}, root.EnumerateObject().Select(x=>x.Name).ToArray());
            Assert.IsFalse(message.PayloadJson.Contains("private",StringComparison.OrdinalIgnoreCase));
            kinds.Add(root.GetProperty("entityKind").GetString()!);
        }
        CollectionAssert.AreEquivalent(new[] {"catalog-group","catalog-item","supplier-route","supplier-followup","supplier-route-audit"}, kinds.ToArray());
    }

    [TestMethod]
    public void DisabledByDefaultAndRejectsSharedStreamAndBankKinds()
    {
        var flags = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>()).Build();
        Assert.IsFalse(ConfigAnalyticsChange.IsEnabled(flags));
        Assert.AreEqual(ConfigAnalyticsChange.StreamName,ConfigAnalyticsChange.ResolveStream(flags));
        flags["Redis:AnalyticsIngestion:StreamName"] = "dhole.config.realtime.v1";
        Assert.ThrowsExactly<InvalidOperationException>(()=>ConfigAnalyticsChange.ResolveStream(flags));
        Assert.ThrowsExactly<ArgumentException>(()=>ConfigAnalyticsChange.Create("supplier-bank",Guid.NewGuid(),"updated",DateTimeOffset.UtcNow));
    }
}
