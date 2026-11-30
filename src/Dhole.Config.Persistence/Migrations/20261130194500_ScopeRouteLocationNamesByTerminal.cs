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
        // Database-managed discriminator, independent of REST/domain model.
        // Immutable group slugs also support catalogs created after this migration.
        migrationBuilder.Sql("""
            ALTER TABLE config."CatalogItems"
                ADD COLUMN name_terminal_scope text NOT NULL DEFAULT '';

            CREATE FUNCTION config.set_catalog_item_name_terminal_scope()
            RETURNS trigger LANGUAGE plpgsql AS $$
            DECLARE
                group_slug text;
            BEGIN
                SELECT slug INTO group_slug FROM config."CatalogGroups"
                    WHERE id = NEW.catalog_group_id;
                NEW.name_terminal_scope := CASE
                    WHEN group_slug IN ('pol', 'poe', 'pod') THEN
                        CASE
                            WHEN upper(btrim(NEW.metadata_json->>'terminalType')) IN ('CY','SD','APT')
                                THEN upper(btrim(NEW.metadata_json->>'terminalType'))
                            WHEN upper(btrim(NEW.metadata_json->>'transportMode')) = 'LAND' THEN 'SD'
                            WHEN upper(btrim(NEW.metadata_json->>'transportMode')) = 'AIR' THEN 'APT'
                            WHEN group_slug = 'pod' THEN 'SD'
                            ELSE 'CY'
                        END
                    ELSE ''
                END;
                RETURN NEW;
            END;
            $$;

            CREATE TRIGGER catalog_item_name_terminal_scope
            BEFORE INSERT OR UPDATE ON config."CatalogItems"
            FOR EACH ROW EXECUTE FUNCTION config.set_catalog_item_name_terminal_scope();

            UPDATE config."CatalogItems" i SET name_terminal_scope = ''
            FROM config."CatalogGroups" g
            WHERE i.catalog_group_id = g.id AND g.slug IN ('pol','poe','pod');

            CREATE UNIQUE INDEX "IX_CatalogItems_group_name_terminal"
                ON config."CatalogItems" (catalog_group_id, name, name_terminal_scope)
                WHERE is_deleted = false;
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
        migrationBuilder.Sql("""
            DROP INDEX config."IX_CatalogItems_group_name_terminal";
            DROP TRIGGER catalog_item_name_terminal_scope ON config."CatalogItems";
            DROP FUNCTION config.set_catalog_item_name_terminal_scope();
            ALTER TABLE config."CatalogItems" DROP COLUMN name_terminal_scope;
            """);
    }
}
