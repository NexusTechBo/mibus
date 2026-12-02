using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class RoutesAndPublicAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RequirePublicRole();

        migrationBuilder.CreateTable(
            name: "routes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                line_id = table.Column<Guid>(type: "uuid", nullable: false),
                direction = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                version = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                geom = table.Column<LineString>(type: "geometry(LineString,4326)", nullable: false),
                display_geom = table.Column<LineString>(type: "geometry(LineString,4326)", nullable: false),
                length_m = table.Column<int>(type: "integer", nullable: false),
                published_by = table.Column<Guid>(type: "uuid", nullable: true),
                published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_routes", x => x.id);
                table.UniqueConstraint("ak_routes_tenant_id_id", x => new { x.tenant_id, x.id });
                table.CheckConstraint("ck_routes_direction", "direction IN ('Outbound', 'Inbound')");
                table.CheckConstraint("ck_routes_length_m", "length_m > 0");
                table.CheckConstraint("ck_routes_published_at", "(status = 'Draft') = (published_at IS NULL)");
                table.CheckConstraint("ck_routes_status", "status IN ('Draft', 'Published', 'Archived')");
                table.CheckConstraint("ck_routes_version", "version >= 1");
                table.ForeignKey(
                    name: "fk_routes_lines_tenant_id_line_id",
                    columns: x => new { x.tenant_id, x.line_id },
                    principalTable: "lines",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_routes_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_routes_users_published_by",
                    column: x => x.published_by,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "route_landmarks",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                route_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                geom = table.Column<Point>(type: "geometry(Point,4326)", nullable: false),
                progress_m = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_route_landmarks", x => x.id);
                table.CheckConstraint("ck_route_landmarks_progress_m", "progress_m >= 0");
                table.ForeignKey(
                    name: "fk_route_landmarks_routes_tenant_id_route_id",
                    columns: x => new { x.tenant_id, x.route_id },
                    principalTable: "routes",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_route_landmarks_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_route_landmarks_route_id_progress_m",
            table: "route_landmarks",
            columns: new[] { "route_id", "progress_m" });

        migrationBuilder.CreateIndex(
            name: "ix_route_landmarks_tenant_id_route_id",
            table: "route_landmarks",
            columns: new[] { "tenant_id", "route_id" });

        migrationBuilder.CreateIndex(
            name: "ix_routes_geom",
            table: "routes",
            column: "geom")
            .Annotation("Npgsql:IndexMethod", "gist");

        migrationBuilder.CreateIndex(
            name: "ix_routes_line_id_direction_draft",
            table: "routes",
            columns: new[] { "line_id", "direction" },
            unique: true,
            filter: "status = 'Draft'");

        migrationBuilder.CreateIndex(
            name: "ix_routes_line_id_direction_published",
            table: "routes",
            columns: new[] { "line_id", "direction" },
            unique: true,
            filter: "status = 'Published'");

        migrationBuilder.CreateIndex(
            name: "ix_routes_line_id_direction_version",
            table: "routes",
            columns: new[] { "line_id", "direction", "version" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_routes_published_by",
            table: "routes",
            column: "published_by");

        migrationBuilder.CreateIndex(
            name: "ix_routes_tenant_id_line_id",
            table: "routes",
            columns: new[] { "tenant_id", "line_id" });

        migrationBuilder.Sql("""
            CREATE INDEX ix_routes_display_geog_published ON routes
            USING gist ((display_geom::geography)) WHERE status = 'Published';
            """);

        migrationBuilder.EnableTenantRls("routes");
        migrationBuilder.EnableTenantRls("route_landmarks");
        migrationBuilder.CreateRouteImmutabilityTriggers();

        migrationBuilder.EnablePublicRead("tenants", "status = 'Active'", "id", "name");
        migrationBuilder.EnablePublicRead(
            "lines",
            "active AND EXISTS (SELECT 1 FROM tenants t WHERE t.id = lines.tenant_id)",
            "id", "tenant_id", "code", "name", "color", "active");
        migrationBuilder.EnablePublicRead(
            "routes",
            "status = 'Published' AND EXISTS (SELECT 1 FROM lines l WHERE l.id = routes.line_id)",
            "id", "line_id", "direction", "version", "status", "length_m", "display_geom", "published_at");
        migrationBuilder.EnablePublicRead(
            "route_landmarks",
            "EXISTS (SELECT 1 FROM routes r WHERE r.id = route_landmarks.route_id)",
            "id", "route_id", "name", "geom", "progress_m");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisablePublicRead("lines");
        migrationBuilder.DisablePublicRead("tenants");

        migrationBuilder.DropTable(
            name: "route_landmarks");

        migrationBuilder.DropTable(
            name: "routes");

        migrationBuilder.DropRouteImmutabilityTriggers();
    }
}
