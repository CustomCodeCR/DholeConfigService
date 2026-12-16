using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Config.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261209210000_RestoreSrmRoadTransportCategory")]
public sealed class RestoreSrmRoadTransportCategory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
UPDATE config."CatalogItems" ci SET is_active=true, updated_at_utc=now(), updated_by='migration-srm-road-transport'
FROM config."CatalogGroups" cg WHERE ci.catalog_group_id=cg.id AND cg.slug='srm-supplier-types'
AND ci.slug='road-transport' AND ci.is_deleted=false AND cg.is_deleted=false;
""");
    }
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
UPDATE config."CatalogItems" ci SET is_active=false, updated_at_utc=now(), updated_by='migration-srm-road-transport-rollback'
FROM config."CatalogGroups" cg WHERE ci.catalog_group_id=cg.id AND cg.slug='srm-supplier-types'
AND ci.slug='road-transport' AND ci.is_deleted=false AND cg.is_deleted=false;
""");
    }
}
