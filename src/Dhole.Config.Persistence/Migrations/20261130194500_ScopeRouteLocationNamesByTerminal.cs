using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Config.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261130194500_ScopeRouteLocationNamesByTerminal")]
public sealed class ScopeRouteLocationNamesByTerminal : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$
            DECLARE
                route_ids uuid[];
                pod_id uuid;
            BEGIN
                SELECT array_agg(id) INTO route_ids FROM config."CatalogGroups"
                WHERE slug IN ('pol', 'poe', 'pod');
                SELECT id INTO pod_id FROM config."CatalogGroups" WHERE slug = 'pod';
                IF COALESCE(cardinality(route_ids), 0) <> 3 OR pod_id IS NULL THEN
                    RAISE EXCEPTION 'Route catalogs missing; cannot safely change name uniqueness';
                END IF;
                EXECUTE format($idx$
                    CREATE UNIQUE INDEX "IX_CatalogItems_group_name_terminal"
                    ON config."CatalogItems" (catalog_group_id, name,
                        (CASE WHEN catalog_group_id = ANY (%L::uuid[]) THEN
                            CASE
                                WHEN upper(btrim(metadata_json->>'terminalType')) IN ('CY','SD','APT')
                                    THEN upper(btrim(metadata_json->>'terminalType'))
                                WHEN upper(btrim(metadata_json->>'transportMode')) = 'LAND' THEN 'SD'
                                WHEN upper(btrim(metadata_json->>'transportMode')) = 'AIR' THEN 'APT'
                                WHEN catalog_group_id = %L::uuid THEN 'SD'
                                ELSE 'CY'
                            END
                        ELSE '' END))
                    WHERE is_deleted = false
                $idx$, route_ids::text, pod_id::text);
            END $$;
            """);
        migrationBuilder.DropIndex(name: "IX_CatalogItems_catalog_group_id_name", schema: "config", table: "CatalogItems");
        migrationBuilder.CreateIndex(
            name: "IX_CatalogItems_catalog_group_id_name", schema: "config", table: "CatalogItems",
            columns: new[] { "catalog_group_id", "name" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Fail transaction if active same-name routes coexist. Never delete historical data.
        migrationBuilder.DropIndex(name: "IX_CatalogItems_catalog_group_id_name", schema: "config", table: "CatalogItems");
        migrationBuilder.CreateIndex(
            name: "IX_CatalogItems_catalog_group_id_name", schema: "config", table: "CatalogItems",
            columns: new[] { "catalog_group_id", "name" }, unique: true, filter: "is_deleted = false");
        migrationBuilder.Sql("""DROP INDEX config."IX_CatalogItems_group_name_terminal";""");
    }
}
