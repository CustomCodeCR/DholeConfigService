using Dhole.Config.Api.Endpoints;
using Dhole.Config.Persistence.DbContexts;
using Dhole.Config.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class PodLocationMetadataMigrationTests
{
    [TestMethod]
    public async Task RepairPreservesPodIdentityAndExplicitMetadataAndRejectsConflictingEvidence()
    {
        var connection = Environment.GetEnvironmentVariable("CRM_CONFIG_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connection))
            Assert.Inconclusive("Real PostgreSQL required for historical POD repair.");
        await using var db = new ServiceDbContext(new DbContextOptionsBuilder<ServiceDbContext>()
            .UseNpgsql(connection).Options);
        await db.Database.MigrateAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var groups = await db.CatalogGroups.AsNoTracking().Where(g => g.Slug == "pol" || g.Slug == "poe" || g.Slug == "pod")
            .ToDictionaryAsync(g => g.Slug, g => g.Id);
        foreach (var role in new[] { "pol", "poe", "pod" })
        {
            if (groups.ContainsKey(role)) continue;
            var groupId = Guid.NewGuid();
            var code = "TEST-" + groupId.ToString("N");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO config."CatalogGroups" (id, code, slug, name, is_system, is_active, created_at_utc, created_by, is_deleted)
                VALUES ({groupId}, {code}, {role}, {code}, false, true, now(), 'pod-repair-test', false)
                """);
            groups[role] = groupId;
        }
        var suffix = Guid.NewGuid().ToString("N");
        async Task<Guid> Add(string role, string name, string metadata, bool active = true)
        {
            var id = Guid.NewGuid();
            var code = "TEST-" + id.ToString("N");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO config."CatalogItems" (id, catalog_group_id, code, slug, name, value,
                    metadata_json, sort_order, is_system, is_active, created_at_utc, created_by, is_deleted)
                VALUES ({id}, {groups[role]}, {code}, {code.ToLowerInvariant()}, {name}, {name},
                    {metadata}::jsonb, 0, false, {active}, now(), 'pod-repair-test', false)
                """);
            return id;
        }
        var name = "San Jose, Costa Rica " + suffix;
        var accent = "San José, Costa Rica " + suffix;
        const string cr = """{"countryCode":"CR","terminalType":"SD"}""";
        const string pa = """{"countryCode":"PA","terminalType":"SD"}""";
        const string missing = """{"terminalType":"SD","transportMode":"Maritime","retained":"yes"}""";
        await Add("pol", name, cr);
        await Add("poe", name, cr);
        var target = await Add("pod", accent, missing);
        var explicitName = "Explicit " + suffix;
        await Add("pol", explicitName, cr);
        var explicitPod = await Add("pod", explicitName, pa);
        var conflictName = "Conflict " + suffix;
        await Add("pol", conflictName, cr);
        await Add("poe", conflictName, pa);
        var conflictPod = await Add("pod", conflictName, missing);
        var archivedName = "Archived " + suffix;
        await Add("poe", archivedName, cr, false);
        var archivedPod = await Add("pod", archivedName, missing);
        var cyName = "Port " + suffix;
        await Add("pol", cyName, cr);
        var cyPod = await Add("pod", cyName, """{"terminalType":"CY"}""");
        // Execute the exact migration SQL without EF composite-format processing of JSON and regex braces.
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = tx.GetDbTransaction();
        command.CommandText = RepairLegacyPodLocationMetadata.RepairSql;
        await command.ExecuteNonQueryAsync();
        await command.ExecuteNonQueryAsync();
        async Task<string?> Metadata(Guid id) => await db.CatalogItems.AsNoTracking()
            .Where(i => i.Id == id).Select(i => i.MetadataJson).SingleAsync();
        var result = OperationsRouteLocationEndpoints.ReadLocation(target, accent, await Metadata(target));
        Assert.IsNotNull(result);
        Assert.AreEqual(target, result.Id);
        Assert.AreEqual("CR", result.CountryCode);
        Assert.AreEqual("SD", result.TerminalType);
        Assert.Contains("retained", (await Metadata(target))!);
        Assert.AreEqual("PA", OperationsRouteLocationEndpoints.ReadLocation(explicitPod, explicitName, await Metadata(explicitPod))!.CountryCode);
        Assert.IsNull(OperationsRouteLocationEndpoints.ReadLocation(conflictPod, conflictName, await Metadata(conflictPod)));
        Assert.IsNull(OperationsRouteLocationEndpoints.ReadLocation(archivedPod, archivedName, await Metadata(archivedPod)));
        Assert.IsNull(OperationsRouteLocationEndpoints.ReadLocation(cyPod, cyName, await Metadata(cyPod)));
        var historic = Guid.NewGuid();
        var recovered = OperationsRouteLocationEndpoints.Recover(
            new(historic, "pod", name, "CR"), [new("pod", accent, accent, result)]);
        Assert.AreEqual(target, recovered!.CanonicalId);
        await tx.RollbackAsync();
    }
}
