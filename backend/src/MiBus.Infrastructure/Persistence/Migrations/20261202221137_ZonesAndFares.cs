using System;
using MiBus.Domain.Zones;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class ZonesAndFares : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "fare_tables",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                line_id = table.Column<Guid>(type: "uuid", nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                published_by = table.Column<Guid>(type: "uuid", nullable: true),
                published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_fare_tables", x => x.id);
                table.UniqueConstraint("ak_fare_tables_tenant_id_id", x => new { x.tenant_id, x.id });
                table.CheckConstraint("ck_fare_tables_effective_from", "status = 'Draft' OR effective_from IS NOT NULL");
                table.CheckConstraint("ck_fare_tables_published_at", "(status = 'Draft') = (published_at IS NULL)");
                table.CheckConstraint("ck_fare_tables_status", "status IN ('Draft', 'Published', 'Archived')");
                table.CheckConstraint("ck_fare_tables_version", "version >= 1");
                table.ForeignKey(
                    name: "fk_fare_tables_lines_tenant_id_line_id",
                    columns: x => new { x.tenant_id, x.line_id },
                    principalTable: "lines",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_fare_tables_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_fare_tables_users_published_by",
                    column: x => x.published_by,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "zones",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                geom = table.Column<Polygon>(type: "geometry(Polygon,4326)", nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_zones", x => x.id);
                table.UniqueConstraint("ak_zones_tenant_id_id", x => new { x.tenant_id, x.id });
                table.CheckConstraint("ck_zones_geom_valid", "ST_IsValid(geom)");
                table.CheckConstraint("ck_zones_status", "status IN ('Active', 'Archived')");
                table.ForeignKey(
                    name: "fk_zones_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "fare_categories",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                fare_table_id = table.Column<Guid>(type: "uuid", nullable: false),
                category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                calculation = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                discount_percent = table.Column<int>(type: "integer", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_fare_categories", x => x.id);
                table.CheckConstraint("ck_fare_categories_calculation", "calculation IN ('FixedAmount', 'DiscountPercent')");
                table.CheckConstraint("ck_fare_categories_category", "category IN ('General', 'Student', 'Senior')");
                table.CheckConstraint("ck_fare_categories_discount_percent", "discount_percent BETWEEN 1 AND 100");
                table.CheckConstraint("ck_fare_categories_fixed_amount", "calculation = 'DiscountPercent' OR discount_percent IS NULL");
                table.CheckConstraint("ck_fare_categories_general", "category <> 'General' OR calculation = 'FixedAmount'");
                table.ForeignKey(
                    name: "fk_fare_categories_fare_tables_tenant_id_fare_table_id",
                    columns: x => new { x.tenant_id, x.fare_table_id },
                    principalTable: "fare_tables",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_fare_categories_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "fare_rules",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                fare_table_id = table.Column<Guid>(type: "uuid", nullable: false),
                origin_zone_id = table.Column<Guid>(type: "uuid", nullable: false),
                destination_zone_id = table.Column<Guid>(type: "uuid", nullable: false),
                origin_zone_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                destination_zone_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                category = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                amount_cents = table.Column<int>(type: "integer", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_fare_rules", x => x.id);
                table.CheckConstraint("ck_fare_rules_amount_cents", "amount_cents >= 0");
                table.CheckConstraint("ck_fare_rules_category", "category IN ('General', 'Student', 'Senior')");
                table.CheckConstraint("ck_fare_rules_symmetric", "origin_zone_id <= destination_zone_id");
                table.CheckConstraint("ck_fare_rules_zone_names", "(origin_zone_name IS NULL) = (destination_zone_name IS NULL)");
                table.ForeignKey(
                    name: "fk_fare_rules_fare_tables_tenant_id_fare_table_id",
                    columns: x => new { x.tenant_id, x.fare_table_id },
                    principalTable: "fare_tables",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_fare_rules_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_fare_rules_zones_tenant_id_destination_zone_id",
                    columns: x => new { x.tenant_id, x.destination_zone_id },
                    principalTable: "zones",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_fare_rules_zones_tenant_id_origin_zone_id",
                    columns: x => new { x.tenant_id, x.origin_zone_id },
                    principalTable: "zones",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_fare_categories_fare_table_id_category",
            table: "fare_categories",
            columns: new[] { "fare_table_id", "category" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_fare_categories_tenant_id_fare_table_id",
            table: "fare_categories",
            columns: new[] { "tenant_id", "fare_table_id" });

        migrationBuilder.CreateIndex(
            name: "ix_fare_rules_destination_zone_id",
            table: "fare_rules",
            column: "destination_zone_id");

        migrationBuilder.CreateIndex(
            name: "ix_fare_rules_origin_zone_id",
            table: "fare_rules",
            column: "origin_zone_id");

        migrationBuilder.CreateIndex(
            name: "ix_fare_rules_segment_category",
            table: "fare_rules",
            columns: new[] { "fare_table_id", "origin_zone_id", "destination_zone_id", "category" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_fare_rules_tenant_id_destination_zone_id",
            table: "fare_rules",
            columns: new[] { "tenant_id", "destination_zone_id" });

        migrationBuilder.CreateIndex(
            name: "ix_fare_rules_tenant_id_fare_table_id",
            table: "fare_rules",
            columns: new[] { "tenant_id", "fare_table_id" });

        migrationBuilder.CreateIndex(
            name: "ix_fare_rules_tenant_id_origin_zone_id",
            table: "fare_rules",
            columns: new[] { "tenant_id", "origin_zone_id" });

        migrationBuilder.CreateIndex(
            name: "ix_fare_tables_line_id_draft",
            table: "fare_tables",
            column: "line_id",
            unique: true,
            filter: "status = 'Draft'");

        migrationBuilder.CreateIndex(
            name: "ix_fare_tables_line_id_effective_from_published",
            table: "fare_tables",
            columns: new[] { "line_id", "effective_from" },
            filter: "status = 'Published'");

        migrationBuilder.CreateIndex(
            name: "ix_fare_tables_line_id_version",
            table: "fare_tables",
            columns: new[] { "line_id", "version" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_fare_tables_published_by",
            table: "fare_tables",
            column: "published_by");

        migrationBuilder.CreateIndex(
            name: "ix_fare_tables_tenant_id_line_id",
            table: "fare_tables",
            columns: new[] { "tenant_id", "line_id" });

        migrationBuilder.CreateIndex(
            name: "ix_zones_geom",
            table: "zones",
            column: "geom")
            .Annotation("Npgsql:IndexMethod", "gist");

        migrationBuilder.Sql("""
            CREATE UNIQUE INDEX ix_zones_tenant_id_name_active ON zones (tenant_id, lower(name)) WHERE status = 'Active';
            """);

        migrationBuilder.EnableTenantRls("zones");
        migrationBuilder.EnableTenantRls("fare_tables");
        migrationBuilder.EnableTenantRls("fare_categories");
        migrationBuilder.EnableTenantRls("fare_rules");
        migrationBuilder.CreateZoneOverlapTrigger(DatabaseErrorCodes.ZoneOverlap, Zone.MaxOverlapM2);
        migrationBuilder.CreateFareImmutabilityTriggers();
        migrationBuilder.ReplaceRouteLandmarksTrigger(lockRoute: true);

        migrationBuilder.EnablePublicRead(
            "fare_tables",
            "status = 'Published' AND EXISTS (SELECT 1 FROM lines l WHERE l.id = fare_tables.line_id)",
            "id", "line_id", "version", "status", "effective_from");
        migrationBuilder.EnablePublicRead(
            "fare_categories",
            "EXISTS (SELECT 1 FROM fare_tables t WHERE t.id = fare_categories.fare_table_id)",
            "id", "fare_table_id", "category", "calculation", "discount_percent");
        migrationBuilder.EnablePublicRead(
            "fare_rules",
            "EXISTS (SELECT 1 FROM fare_tables t WHERE t.id = fare_rules.fare_table_id)",
            "id", "fare_table_id", "origin_zone_id", "destination_zone_id", "origin_zone_name", "destination_zone_name",
            "category", "amount_cents");
        migrationBuilder.EnablePublicRead(
            "zones",
            "EXISTS (SELECT 1 FROM fare_rules r WHERE r.origin_zone_id = zones.id) " +
            "OR EXISTS (SELECT 1 FROM fare_rules r WHERE r.destination_zone_id = zones.id)",
            "id", "name", "geom");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisablePublicRead("zones");

        migrationBuilder.DropTable(
            name: "fare_categories");

        migrationBuilder.DropTable(
            name: "fare_rules");

        migrationBuilder.DropTable(
            name: "fare_tables");

        migrationBuilder.DropTable(
            name: "zones");

        migrationBuilder.ReplaceRouteLandmarksTrigger(lockRoute: false);
        migrationBuilder.DropFareImmutabilityTriggers();
        migrationBuilder.DropZoneOverlapTrigger();
    }
}
