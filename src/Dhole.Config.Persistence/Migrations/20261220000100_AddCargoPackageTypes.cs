using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Config.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261220000100_AddCargoPackageTypes")]
public sealed class AddCargoPackageTypes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        INSERT INTO config."CatalogGroups"
            (id,code,slug,name,description,metadata_json,is_system,is_active,created_at_utc,created_by,is_deleted)
        VALUES ('53b623f8-6ec1-4e29-8633-065507400af6','CARGO_PACKAGE_TYPES','cargo-package-types','Tipos de bulto','Embalajes para mercancías',NULL,TRUE,TRUE,NOW(),'migration',FALSE)
        ON CONFLICT (slug) DO NOTHING;
        INSERT INTO config."CatalogItems"
            (id,catalog_group_id,code,slug,name,description,value,metadata_json,sort_order,is_system,is_active,created_at_utc,created_by,is_deleted)
        SELECT v.id,g.id,v.code,v.slug,v.name,v.description,v.code,v.metadata::jsonb,v.sort_order,TRUE,TRUE,NOW(),'migration',FALSE
        FROM config."CatalogGroups" g CROSS JOIN (VALUES
                ('f7724f71-77de-55d7-89aa-084161aae883'::uuid, 'PALLET', 'pallet', 'Pallet', 'Pallet', '{"nameEn":"Pallet","unCefactCode":"PX"}', 1),
                ('36d44307-03f7-55ee-9b31-aaa68629341d'::uuid, 'BOX', 'box', 'Caja', 'Box', '{"nameEn":"Box","unCefactCode":"BX"}', 2),
                ('6d51a18c-11ae-5821-851a-20d93e6d1b12'::uuid, 'CRATE', 'crate', 'Cajón', 'Crate', '{"nameEn":"Crate","unCefactCode":"CR"}', 3),
                ('ddc668d0-4064-52c6-a993-ad200f0d7130'::uuid, 'SACK', 'sack', 'Saco', 'Sack', '{"nameEn":"Sack","unCefactCode":null}', 4),
                ('b21e2224-987a-58e2-87c6-d97631762294'::uuid, 'BARREL', 'barrel', 'Barril', 'Barrel', '{"nameEn":"Barrel","unCefactCode":null}', 5),
                ('87fb352b-ff53-5479-a195-fa8e1546f63f'::uuid, 'REEL', 'reel', 'Bobina', 'Reel', '{"nameEn":"Reel","unCefactCode":null}', 6),
                ('c01443c6-b5b4-5b13-b45c-1f01c59be888'::uuid, 'ROLL', 'roll', 'Rollo', 'Roll', '{"nameEn":"Roll","unCefactCode":null}', 7),
                ('2287f215-8f9d-541e-905e-7e21f5be7e85'::uuid, 'BALE', 'bale', 'Fardo', 'Bale', '{"nameEn":"Bale","unCefactCode":null}', 8),
                ('cfbcdb6d-2c29-5059-afcd-5a6cf9620921'::uuid, 'JERRICAN', 'jerrican', 'Bidón', 'Jerrican', '{"nameEn":"Jerrican","unCefactCode":null}', 9),
                ('e7941ce0-7c23-5821-9343-5ed277bf709a'::uuid, 'CAGE', 'cage', 'Jaula', 'Cage', '{"nameEn":"Cage","unCefactCode":null}', 10),
                ('418a9499-91f8-5afa-841f-ee2c95dad8bc'::uuid, 'DRUM', 'drum', 'Tambor', 'Drum', '{"nameEn":"Drum","unCefactCode":null}', 11),
                ('411a2a99-aa64-5e7c-8b66-7b9b1e35d2c7'::uuid, 'BAG', 'bag', 'Bolsa', 'Bag', '{"nameEn":"Bag","unCefactCode":"BG"}', 12),
                ('716e104c-17aa-58d3-a9dc-e04cd69e2563'::uuid, 'PACKAGE', 'package', 'Paquete', 'Package', '{"nameEn":"Package","unCefactCode":null}', 13),
                ('ae50cd14-cd66-5ad9-b1fc-8fa674f6b11f'::uuid, 'BUNDLE', 'bundle', 'Atado', 'Bundle', '{"nameEn":"Bundle","unCefactCode":"BE"}', 14),
                ('4c1e693d-e5d1-5e9c-8f54-afac469ca16b'::uuid, 'UNIT', 'unit', 'Unidad', 'Unit', '{"nameEn":"Unit","unCefactCode":null}', 15),
                ('e99d0502-9710-5414-ae53-741c41c719f2'::uuid, 'PARCEL', 'parcel', 'Bulto', 'Parcel', '{"nameEn":"Parcel","unCefactCode":null}', 16),
                ('961de3ae-cb33-527f-abcb-06c2e69aa677'::uuid, 'OTHER', 'other', 'Otros', 'Other', '{"nameEn":"Other","unCefactCode":null}', 17)
        ) AS v(id,code,slug,name,description,metadata,sort_order)
        WHERE g.slug='cargo-package-types' AND NOT g.is_deleted
        ON CONFLICT (catalog_group_id,code) DO NOTHING;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Historical package references must be retained.");
}
