using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Config.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("202611280008_OperationsDestinationProfiles")]
public sealed class OperationsDestinationProfiles20261128 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        INSERT INTO config."CatalogGroups" (id,code,slug,name,description,metadata_json,is_system,is_active,created_at_utc,created_by,is_deleted)
        VALUES (gen_random_uuid(),'OPERATIONS_DESTINATION_PROFILES','operations-destination-profiles','Perfiles de Destino por país',
            'Configuración operativa por país y tipo de responsabilidad; exige aprobación.',
            '{"operations":true,"schemaVersion":1}'::jsonb,true,true,now(),'migration',false)
        ON CONFLICT DO NOTHING;
        INSERT INTO config."CatalogItems" (id,catalog_group_id,code,slug,name,description,value,metadata_json,sort_order,is_system,is_active,created_at_utc,created_by,is_deleted)
        SELECT gen_random_uuid(),cg.id,template.code,template.slug,template.name,
            'Borrador inactivo; no constituye requisitos aduaneros aprobados.',template.code,template.metadata::jsonb,
            template.sort_order,false,false,now(),'migration',false
        FROM config."CatalogGroups" cg CROSS JOIN (VALUES
            ('PA_ENTRY_DRAFT','pa-entry-draft','Panamá — entrada multimodal',
                '{"countryCode":"PA","kind":"ENTRY_TRANSFER","version":1,"approved":false,"fields":["DISCHARGE","TRANSIT_DOCUMENTS","RELEASE","ROAD_TRANSPORT","SEAL","DEPARTURE"]}',10),
            ('PA_FINAL_DRAFT','pa-final-draft','Panamá — destino final',
                '{"countryCode":"PA","kind":"FINAL","version":1,"approved":false,"fields":[]}',20),
            ('CR_FINAL_DRAFT','cr-final-draft','Costa Rica — destino final',
                '{"countryCode":"CR","kind":"FINAL","version":1,"approved":false,"fields":[]}',30)
        ) AS template(code,slug,name,metadata,sort_order)
        WHERE cg.slug='operations-destination-profiles' AND cg.is_deleted=false
        ON CONFLICT DO NOTHING;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Destination profiles may contain business revisions; use a reviewed rollback.");
}
