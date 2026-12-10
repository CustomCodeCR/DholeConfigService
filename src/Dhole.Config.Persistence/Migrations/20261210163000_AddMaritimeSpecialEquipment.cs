using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dhole.Config.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261210163000_AddMaritimeSpecialEquipment")]
public sealed class AddMaritimeSpecialEquipment : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            INSERT INTO config."CatalogItems"
                (id, catalog_group_id, code, slug, name, description, value, metadata_json, sort_order, is_system, is_active, created_at_utc, created_by, is_deleted)
            SELECT v.id, g.id, v.code, v.slug, v.name, v.description, v.code, v.metadata_json::jsonb, v.sort_order, TRUE, TRUE, NOW(), 'migration', FALSE
            FROM config."CatalogGroups" g
            CROSS JOIN (VALUES
                ('71d0c5af-a159-4f22-bbb5-e130633eea6c'::uuid, 'RORO', 'roro', 'RoRo', 'Carga rodada marítima sin contenedor.', '{"kind":"roro","modalities":["Maritime"],"shipmentModes":["FCL"],"requiresCargoDimensions":true,"freightBases":["PerShipment","PerCbm"]}', 300),
                ('f6128238-e6c7-439d-9645-923413e44f86'::uuid, 'BREAKBULK', 'break-bulk', 'Break Bulk', 'Carga general marítima no contenerizada.', '{"kind":"break-bulk","modalities":["Maritime"],"shipmentModes":["FCL"],"requiresCargoDimensions":true,"freightBases":["PerShipment","PerCbm"]}', 310)
            ) AS v(id, code, slug, name, description, metadata_json, sort_order)
            WHERE g.slug = 'container-types' AND NOT g.is_deleted
            ON CONFLICT (catalog_group_id, code) DO NOTHING;
            """
        );
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DELETE FROM config."CatalogItems"
            WHERE id IN (
                '71d0c5af-a159-4f22-bbb5-e130633eea6c',
                'f6128238-e6c7-439d-9645-923413e44f86'
            );
            """
        );
    }
}
