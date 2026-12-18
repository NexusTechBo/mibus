using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class Alerts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddUniqueConstraint(
            name: "ak_trips_tenant_id_id",
            table: "trips",
            columns: new[] { "tenant_id", "id" });

        migrationBuilder.CreateTable(
            name: "alert_settings",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                off_route_enabled = table.Column<bool>(type: "boolean", nullable: false),
                off_route_m = table.Column<int>(type: "integer", nullable: false),
                off_route_minutes = table.Column<int>(type: "integer", nullable: false),
                stopped_enabled = table.Column<bool>(type: "boolean", nullable: false),
                stopped_minutes = table.Column<int>(type: "integer", nullable: false),
                terminal_radius_m = table.Column<int>(type: "integer", nullable: false),
                no_signal_enabled = table.Column<bool>(type: "boolean", nullable: false),
                no_signal_minutes = table.Column<int>(type: "integer", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_alert_settings", x => x.id);
                table.CheckConstraint("ck_alert_settings_no_signal_minutes", "no_signal_minutes BETWEEN 1 AND 30");
                table.CheckConstraint("ck_alert_settings_off_route_m", "off_route_m BETWEEN 100 AND 2000");
                table.CheckConstraint("ck_alert_settings_off_route_minutes", "off_route_minutes BETWEEN 1 AND 30");
                table.CheckConstraint("ck_alert_settings_stopped_minutes", "stopped_minutes BETWEEN 3 AND 60");
                table.CheckConstraint("ck_alert_settings_terminal_radius_m", "terminal_radius_m BETWEEN 100 AND 1000");
                table.ForeignKey(
                    name: "fk_alert_settings_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "alerts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                line_id = table.Column<Guid>(type: "uuid", nullable: false),
                bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                driver_id = table.Column<Guid>(type: "uuid", nullable: false),
                shift_id = table.Column<Guid>(type: "uuid", nullable: false),
                trip_id = table.Column<Guid>(type: "uuid", nullable: true),
                direction = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                close_reason = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                peak_off_route_m = table.Column<int>(type: "integer", nullable: true),
                stopped_progress_m = table.Column<int>(type: "integer", nullable: true),
                landmark_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                geom = table.Column<Point>(type: "geometry(Point,4326)", nullable: true),
                acknowledged_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                acknowledged_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_alerts", x => x.id);
                table.CheckConstraint("ck_alerts_acknowledged", "(acknowledged_at IS NULL) = (acknowledged_by_user_id IS NULL)");
                table.CheckConstraint("ck_alerts_close_reason", "close_reason IS NULL OR close_reason IN ('Resolved', 'ShiftEnded')");
                table.CheckConstraint("ck_alerts_closed", "(closed_at IS NULL) = (close_reason IS NULL)");
                table.CheckConstraint("ck_alerts_direction", "direction IS NULL OR direction IN ('Outbound', 'Inbound')");
                table.CheckConstraint("ck_alerts_note", "note IS NULL OR char_length(note) <= 500");
                table.CheckConstraint("ck_alerts_peak_off_route_m", "peak_off_route_m IS NULL OR peak_off_route_m >= 0");
                table.CheckConstraint("ck_alerts_period", "closed_at IS NULL OR closed_at >= opened_at");
                table.CheckConstraint("ck_alerts_started_at", "started_at <= opened_at");
                table.CheckConstraint("ck_alerts_stopped_progress_m", "stopped_progress_m IS NULL OR stopped_progress_m >= 0");
                table.CheckConstraint("ck_alerts_type", "type IN ('OffRoute', 'Stopped', 'NoSignal')");
                table.ForeignKey(
                    name: "fk_alerts_buses_tenant_id_bus_id",
                    columns: x => new { x.tenant_id, x.bus_id },
                    principalTable: "buses",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_alerts_drivers_tenant_id_driver_id",
                    columns: x => new { x.tenant_id, x.driver_id },
                    principalTable: "drivers",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_alerts_lines_tenant_id_line_id",
                    columns: x => new { x.tenant_id, x.line_id },
                    principalTable: "lines",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_alerts_shifts_tenant_id_shift_id",
                    columns: x => new { x.tenant_id, x.shift_id },
                    principalTable: "shifts",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_alerts_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_alerts_trips_tenant_id_trip_id",
                    columns: x => new { x.tenant_id, x.trip_id },
                    principalTable: "trips",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_alerts_users_acknowledged_by_user_id",
                    column: x => x.acknowledged_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_alert_settings_tenant_id",
            table: "alert_settings",
            column: "tenant_id",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_alerts_acknowledged_by_user_id",
            table: "alerts",
            column: "acknowledged_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_alerts_shift_id_type_open",
            table: "alerts",
            columns: new[] { "shift_id", "type" },
            unique: true,
            filter: "closed_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_alerts_tenant_id_bus_id_opened_at",
            table: "alerts",
            columns: new[] { "tenant_id", "bus_id", "opened_at" });

        migrationBuilder.CreateIndex(
            name: "ix_alerts_tenant_id_driver_id",
            table: "alerts",
            columns: new[] { "tenant_id", "driver_id" });

        migrationBuilder.CreateIndex(
            name: "ix_alerts_tenant_id_line_id_open",
            table: "alerts",
            columns: new[] { "tenant_id", "line_id" },
            filter: "closed_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_alerts_tenant_id_opened_at",
            table: "alerts",
            columns: new[] { "tenant_id", "opened_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_alerts_tenant_id_shift_id",
            table: "alerts",
            columns: new[] { "tenant_id", "shift_id" });

        migrationBuilder.CreateIndex(
            name: "ix_alerts_tenant_id_trip_id",
            table: "alerts",
            columns: new[] { "tenant_id", "trip_id" });

        migrationBuilder.EnableTenantRlsWithColumnUpdates(
            "alerts",
            "closed_at",
            "close_reason",
            "peak_off_route_m",
            "acknowledged_by_user_id",
            "acknowledged_at",
            "note",
            "updated_at");
        migrationBuilder.EnableTenantRlsWithColumnUpdates(
            "alert_settings",
            "off_route_enabled",
            "off_route_m",
            "off_route_minutes",
            "stopped_enabled",
            "stopped_minutes",
            "terminal_radius_m",
            "no_signal_enabled",
            "no_signal_minutes",
            "updated_at");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "alert_settings");

        migrationBuilder.DropTable(
            name: "alerts");

        migrationBuilder.DropUniqueConstraint(
            name: "ak_trips_tenant_id_id",
            table: "trips");
    }
}
