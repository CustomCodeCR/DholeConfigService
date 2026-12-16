using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Config.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("202611280005_OperationsTransitionRules")]
public sealed class OperationsTransitionRules20261128 : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // An existing catalog is reused; no approved rule is seeded or enabled.
        migrationBuilder.Sql("""
            INSERT INTO config."CatalogGroups" (id,code,slug,name,description,metadata_json,is_system,is_active,created_at_utc,created_by,is_deleted)
            VALUES (gen_random_uuid(),'OPERATIONS_TRANSITION_RULES','operations-transition-rules','Reglas de transición operativa',
                'Plantillas de Origen a Tránsito; requieren aprobación expresa.',
                '{"operations":true,"schemaVersion":1}'::jsonb,true,true,now(),'migration',false)
            ON CONFLICT DO NOTHING;
            INSERT INTO config."CatalogItems" (id,catalog_group_id,code,slug,name,description,value,metadata_json,sort_order,is_system,is_active,created_at_utc,created_by,is_deleted)
            SELECT gen_random_uuid(),cg.id,'ORIGIN_TRANSIT_DRAFT','origin-transit-draft',
                'Origen a Tránsito (borrador)','Propuesta inactiva. No constituye una política aprobada.','ORIGIN_TRANSIT_DRAFT',
                '{"version":1,"approved":false,"validFromUtc":"2026-11-28T00:00:00Z","validToUtc":null,"mode":"MANUAL","scope":{"fromStage":"COORDINACION_ORIGEN","toStage":"TRANSITO"},"criteria":[{"code":"ETD","requirement":"PENDING_ALLOWED"},{"code":"ETA","requirement":"PENDING_ALLOWED"},{"code":"ACTUAL_DEPARTURE","requirement":"PENDING_ALLOWED"},{"code":"PRICING_RESOLVED","requirement":"PENDING_ALLOWED"}]}'::jsonb,
                10,false,false,now(),'migration',false
            FROM config."CatalogGroups" cg WHERE cg.slug='operations-transition-rules' AND cg.is_deleted=false
            ON CONFLICT DO NOTHING;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Transition configuration may contain business revisions; use a reviewed rollback.");
}
