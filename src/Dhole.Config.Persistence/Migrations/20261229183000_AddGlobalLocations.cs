using Dhole.Config.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dhole.Config.Persistence.Migrations;

[DbContext(typeof(ServiceDbContext))]
[Migration("20261229183000_AddGlobalLocations")]
public sealed class AddGlobalLocations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE config.global_locations (
            id uuid PRIMARY KEY,
            country text NOT NULL,
            kind text NOT NULL,
            codes text[] NOT NULL,
            names text[] NOT NULL,
            data jsonb NOT NULL
        );
        CREATE INDEX global_locations_country ON config.global_locations (country);
        CREATE INDEX global_locations_codes ON config.global_locations USING gin (codes);
        CREATE INDEX global_locations_names ON config.global_locations USING gin (names);

        CREATE TABLE config.global_location_sync (
            feed text PRIMARY KEY,
            attempted_at timestamptz NOT NULL,
            succeeded_at timestamptz,
            last_modified timestamptz,
            etag text
        );

        INSERT INTO config.global_locations VALUES (
            md5('geonames:1566083')::uuid, 'VN', 'CITY', ARRAY['VNSGN'],
            ARRAY['HOCHIMINH', 'HOCHIMINHCITY', 'THANHPHOHOCHIMINH', 'SAIGON'],
            '{"Name":"Ho Chi Minh City","Country":"VN","Kind":"CITY","Region":"79","Code":"VNSGN",
              "Aliases":["Ho Chi Minh","Hồ Chí Minh","Thành phố Hồ Chí Minh","Saigon","Sài Gòn"],
              "Latitude":10.82302,"Longitude":106.62965,"Source":"geonames:1566083"}'
        ), (
            md5('unlocode:port:VNSGN')::uuid, 'VN', 'PORT', ARRAY['VNSGN'],
            ARRAY['HOCHIMINHCITYPUERTOVNSGN'],
            '{"Name":"Ho Chi Minh City · Puerto VNSGN","Country":"VN","Kind":"PORT","Region":"SG","Code":"VNSGN",
              "Aliases":[],"Latitude":10.7666666667,"Longitude":106.6666666667,"Source":"unlocode:port:VNSGN"}'
        ), (
            md5('country:VN')::uuid, 'VN', 'COUNTRY', ARRAY['VN','VNM'], ARRAY['VIETNAM'],
            '{"Name":"Vietnam","Country":"VN","Kind":"COUNTRY","Code":"VN","Iso3":"VNM","Aliases":[],"Source":"country:VN"}'
        );
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE config.global_location_sync, config.global_locations;");
}
