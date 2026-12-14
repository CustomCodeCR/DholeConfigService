using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Config.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261214172000_RepairLegacyPodLocationMetadata")]
public sealed class RepairLegacyPodLocationMetadata : Migration
{
    // Copy only unanimous explicit country metadata from verified active SD catalog rows.
    // Preserve existing POD identities, names, and explicit countries.
    public const string RepairSql = """
        WITH verified_sd AS (
            SELECT regexp_replace(translate(upper(btrim(i.name)), 'ÁÉÍÓÚÜÑ', 'AEIOUUN'), '[^A-Z0-9]+', '', 'g') AS location_key,
                   upper(btrim(i.metadata_json->>'countryCode')) AS country
            FROM config."CatalogItems" i
            JOIN config."CatalogGroups" g ON g.id = i.catalog_group_id
            WHERE g.slug IN ('pol','poe','pod') AND g.is_active AND NOT g.is_deleted
              AND i.is_active AND NOT i.is_deleted
              AND upper(btrim(i.metadata_json->>'terminalType')) = 'SD'
              AND upper(btrim(i.metadata_json->>'countryCode')) ~ '^[A-Z]{2}$'
        ), consensus AS (
            SELECT location_key, min(country) AS country
            FROM verified_sd
            WHERE location_key <> ''
            GROUP BY location_key
            HAVING count(DISTINCT country) = 1
        )
        UPDATE config."CatalogItems" p
        SET metadata_json = COALESCE(p.metadata_json, '{}'::jsonb)
              || jsonb_build_object('countryCode', c.country, 'terminalType', 'SD', 'routeRole', 'POD'),
            updated_at_utc = now(), updated_by = 'migration-pod-location-metadata-20261214'
        FROM config."CatalogGroups" g, consensus c
        WHERE p.catalog_group_id = g.id AND g.slug = 'pod'
          AND g.is_active AND NOT g.is_deleted AND p.is_active AND NOT p.is_deleted
          AND (p.metadata_json IS NULL OR jsonb_typeof(p.metadata_json) = 'object')
          AND NULLIF(btrim(p.metadata_json->>'countryCode'), '') IS NULL
          AND (NULLIF(btrim(p.metadata_json->>'terminalType'), '') IS NULL
               OR upper(btrim(p.metadata_json->>'terminalType')) = 'SD')
          AND p.name_terminal_scope = 'SD'
          AND regexp_replace(translate(upper(btrim(p.name)), 'ÁÉÍÓÚÜÑ', 'AEIOUUN'), '[^A-Z0-9]+', '', 'g') = c.location_key;

        -- Restore a missing San Jose POD only if both original verified SD
        -- source identities agree and no active or archived POD already exists.
        INSERT INTO config."CatalogItems"
            (id, catalog_group_id, code, slug, name, description, value, metadata_json,
             sort_order, is_system, is_active, created_at_utc, created_by, is_deleted)
        SELECT 'd6140000-0000-4000-8000-000000000037'::uuid, g.id,
               'SD_SAN_JOSE_COSTA_RICA', 'san-jose-costa-rica', 'San Jose, Costa Rica',
               'Destino terrestre SD verificado en los catalogos de rutas.',
               'San Jose, Costa Rica',
               '{"countryCode":"CR","terminalType":"SD","routeRole":"POD","transportMode":"Land","pricingWorkflow":true}'::jsonb,
               10080, false, true, now(), 'migration-pod-location-metadata-20261214', false
        FROM config."CatalogGroups" g
        WHERE g.slug = 'pod' AND g.is_active AND NOT g.is_deleted
          AND (SELECT count(*) FROM config."CatalogItems" s
               JOIN config."CatalogGroups" sg ON sg.id = s.catalog_group_id
               WHERE ((s.id = 'c2600000-0000-4000-8000-000000000008'::uuid AND sg.slug = 'pol')
                   OR (s.id = 'c2610000-0000-4000-8000-000000000008'::uuid AND sg.slug = 'poe'))
                 AND s.is_active AND NOT s.is_deleted AND sg.is_active AND NOT sg.is_deleted
                 AND upper(btrim(s.metadata_json->>'countryCode')) = 'CR'
                 AND upper(btrim(s.metadata_json->>'terminalType')) = 'SD'
                 AND regexp_replace(translate(upper(btrim(s.name)), 'ÁÉÍÓÚÜÑ', 'AEIOUUN'), '[^A-Z0-9]+', '', 'g') = 'SANJOSECOSTARICA') = 2
          AND NOT EXISTS (SELECT 1 FROM config."CatalogItems" s
                JOIN config."CatalogGroups" sg ON sg.id = s.catalog_group_id
                WHERE sg.slug IN ('pol','poe','pod') AND sg.is_active AND NOT sg.is_deleted
                  AND s.is_active AND NOT s.is_deleted
                  AND upper(btrim(s.metadata_json->>'terminalType')) = 'SD'
                  AND upper(btrim(s.metadata_json->>'countryCode')) ~ '^[A-Z]{2}
                AND (regexp_replace(translate(upper(btrim(p.name)), 'ÁÉÍÓÚÜÑ', 'AEIOUUN'), '[^A-Z0-9]+', '', 'g') = 'SANJOSECOSTARICA'
                  OR upper(p.code) = 'SD_SAN_JOSE_COSTA_RICA' OR lower(p.slug) = 'san-jose-costa-rica'))
        ON CONFLICT DO NOTHING;
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(RepairSql);

    // Non-destructive rollback: do not remove verified metadata or referenced IDs.
    protected override void Down(MigrationBuilder migrationBuilder) { }
}

                  AND upper(btrim(s.metadata_json->>'countryCode')) <> 'CR'
                  AND regexp_replace(translate(upper(btrim(s.name)), 'ÁÉÍÓÚÜÑ', 'AEIOUUN'), '[^A-Z0-9]+', '', 'g') = 'SANJOSECOSTARICA')
          AND NOT EXISTS (SELECT 1 FROM config."CatalogItems" p WHERE p.catalog_group_id = g.id
                AND (regexp_replace(translate(upper(btrim(p.name)), 'ÁÉÍÓÚÜÑ', 'AEIOUUN'), '[^A-Z0-9]+', '', 'g') = 'SANJOSECOSTARICA'
                  OR upper(p.code) = 'SD_SAN_JOSE_COSTA_RICA' OR lower(p.slug) = 'san-jose-costa-rica'))
        ON CONFLICT DO NOTHING;
        """;

    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(RepairSql);

    // Non-destructive rollback: do not remove verified metadata or referenced IDs.
    protected override void Down(MigrationBuilder migrationBuilder) { }
}
