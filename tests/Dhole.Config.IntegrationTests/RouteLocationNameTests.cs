using Dhole.Config.Persistence.DbContexts;
using Dhole.Config.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Dhole.Config.IntegrationTests;

[TestClass]
public sealed class RouteLocationNameTests
{
    [TestMethod]
    public async Task SameNameDifferentTerminalTypesAreAllowedButSameTypeIsRejected()
    {
        var connection = Environment.GetEnvironmentVariable("CRM_CONFIG_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connection))
            Assert.Inconclusive("Real PostgreSQL required to verify route name uniqueness.");
        await using var db = new ServiceDbContext(new DbContextOptionsBuilder<ServiceDbContext>()
            .UseNpgsql(connection).Options);
        await db.Database.MigrateAsync();
        var repo = new CatalogItemRepository(db);
        foreach (var group in new[] { "pol", "poe", "pod" })
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var suffix = Guid.NewGuid().ToString("N");
            var groupId = await db.CatalogGroups.AsNoTracking().Where(x => x.Slug == group)
                .Select(x => x.Id).SingleOrDefaultAsync();
            if (groupId == Guid.Empty)
            {
                groupId = Guid.NewGuid();
                var groupCode = "TEST-" + suffix;
                var groupName = "Route test " + group + " " + suffix;
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO config."CatalogGroups" (id, code, slug, name,
                        is_system, is_active, created_at_utc, created_by, is_deleted)
                    VALUES ({groupId}, {groupCode}, {group}, {groupName},
                        false, true, now(), 'route-test', false)
                    """);
            }
            var name = "Delaware, Estados Unidos " + suffix;
            const string cy = """{"terminalType":"CY","countryCode":"US","transportMode":"Maritime"}""";
            const string sd = """{"terminalType":"SD","countryCode":"US","transportMode":"Land"}""";
            const string apt = """{"terminalType":"APT","countryCode":"US","transportMode":"Air"}""";
            async Task Insert(string metadata, string token)
            {
                var code = token + suffix;
                var slug = token.ToLowerInvariant() + "-" + suffix;
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO config."CatalogItems" (id, catalog_group_id, code, slug, name, metadata_json,
                        sort_order, is_system, is_active, created_at_utc, created_by, is_deleted)
                    VALUES ({Guid.NewGuid()}, {groupId}, {code}, {slug}, {name}, {metadata}::jsonb,
                        0, false, true, now(), 'route-test', false)
                    """);
            }
            await Insert(cy, "CY");
            Assert.IsTrue(await repo.ExistsByNameAsync(groupId, name, metadataJson: cy));
            Assert.IsFalse(await repo.ExistsByNameAsync(groupId, name, metadataJson: sd));
            await Insert(sd, "SD");
            await Insert(apt, "APT");
            Assert.IsTrue(await repo.ExistsByNameAsync(groupId, name, metadataJson: sd));
            Assert.IsTrue(await repo.ExistsByNameAsync(groupId, name, metadataJson: apt));
            Assert.IsNull(await repo.ResolveLookupAsync(group, name));
            Assert.IsNotNull(await repo.ResolveLookupAsync(group, "sd-" + suffix));
            try
            {
                await Insert(sd, "DUP");
                Assert.Fail("Expected duplicate terminal/name constraint.");
            }
            catch (PostgresException error)
            {
                Assert.AreEqual("23505", error.SqlState);
                Assert.AreEqual("IX_CatalogItems_group_name_terminal", error.ConstraintName);
            }
            await tx.RollbackAsync();
        }
    }
}
