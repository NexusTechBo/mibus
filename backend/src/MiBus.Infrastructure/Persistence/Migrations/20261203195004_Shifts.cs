using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class Shifts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddUniqueConstraint(
            name: "ak_drivers_tenant_id_id",
            table: "drivers",
            columns: new[] { "tenant_id", "id" });

        migrationBuilder.AddUniqueConstraint(
            name: "ak_buses_tenant_id_id",
            table: "buses",
            columns: new[] { "tenant_id", "id" });

        migrationBuilder.CreateTable(
            name: "shifts",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                line_id = table.Column<Guid>(type: "uuid", nullable: false),
                bus_id = table.Column<Guid>(type: "uuid", nullable: false),
                driver_id = table.Column<Guid>(type: "uuid", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                started_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                closed_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                close_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_shifts", x => x.id);
                table.UniqueConstraint("ak_shifts_tenant_id_id", x => new { x.tenant_id, x.id });
                table.CheckConstraint("ck_shifts_ended_at", "(ended_at IS NULL) = (status = 'Active')");
                table.CheckConstraint("ck_shifts_period", "ended_at IS NULL OR ended_at >= started_at");
                table.CheckConstraint("ck_shifts_status", "status IN ('Active', 'Ended', 'ForceClosed', 'AutoClosed', 'Replaced')");
                table.ForeignKey(
                    name: "fk_shifts_buses_tenant_id_bus_id",
                    columns: x => new { x.tenant_id, x.bus_id },
                    principalTable: "buses",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_shifts_drivers_tenant_id_driver_id",
                    columns: x => new { x.tenant_id, x.driver_id },
                    principalTable: "drivers",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_shifts_lines_tenant_id_line_id",
                    columns: x => new { x.tenant_id, x.line_id },
                    principalTable: "lines",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_shifts_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_shifts_users_closed_by_user_id",
                    column: x => x.closed_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_shifts_users_started_by_user_id",
                    column: x => x.started_by_user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "occupancy_reports",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                shift_id = table.Column<Guid>(type: "uuid", nullable: false),
                level = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                reported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_occupancy_reports", x => x.id);
                table.CheckConstraint("ck_occupancy_reports_level", "level IN ('Empty', 'Seats', 'Full')");
                table.ForeignKey(
                    name: "fk_occupancy_reports_shifts_tenant_id_shift_id",
                    columns: x => new { x.tenant_id, x.shift_id },
                    principalTable: "shifts",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_occupancy_reports_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "trips",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                shift_id = table.Column<Guid>(type: "uuid", nullable: false),
                sequence = table.Column<int>(type: "integer", nullable: false),
                direction = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                route_id = table.Column<Guid>(type: "uuid", nullable: false),
                started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                distance_m = table.Column<int>(type: "integer", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_trips", x => x.id);
                table.CheckConstraint("ck_trips_direction", "direction IN ('Outbound', 'Inbound')");
                table.CheckConstraint("ck_trips_distance_m", "distance_m IS NULL OR distance_m >= 0");
                table.CheckConstraint("ck_trips_period", "ended_at IS NULL OR ended_at >= started_at");
                table.CheckConstraint("ck_trips_sequence", "sequence >= 1");
                table.ForeignKey(
                    name: "fk_trips_routes_tenant_id_route_id",
                    columns: x => new { x.tenant_id, x.route_id },
                    principalTable: "routes",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_trips_shifts_tenant_id_shift_id",
                    columns: x => new { x.tenant_id, x.shift_id },
                    principalTable: "shifts",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_trips_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_occupancy_reports_shift_id_reported_at",
            table: "occupancy_reports",
            columns: new[] { "shift_id", "reported_at" },
            descending: new[] { false, true });

        migrationBuilder.CreateIndex(
            name: "ix_occupancy_reports_tenant_id_shift_id",
            table: "occupancy_reports",
            columns: new[] { "tenant_id", "shift_id" });

        migrationBuilder.CreateIndex(
            name: "ix_shifts_bus_id_active",
            table: "shifts",
            column: "bus_id",
            unique: true,
            filter: "status = 'Active'");

        migrationBuilder.CreateIndex(
            name: "ix_shifts_closed_by_user_id",
            table: "shifts",
            column: "closed_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_shifts_driver_id_active",
            table: "shifts",
            column: "driver_id",
            unique: true,
            filter: "status = 'Active'");

        migrationBuilder.CreateIndex(
            name: "ix_shifts_driver_id_started_at",
            table: "shifts",
            columns: new[] { "driver_id", "started_at" });

        migrationBuilder.CreateIndex(
            name: "ix_shifts_started_by_user_id",
            table: "shifts",
            column: "started_by_user_id");

        migrationBuilder.CreateIndex(
            name: "ix_shifts_tenant_id_bus_id",
            table: "shifts",
            columns: new[] { "tenant_id", "bus_id" });

        migrationBuilder.CreateIndex(
            name: "ix_shifts_tenant_id_driver_id",
            table: "shifts",
            columns: new[] { "tenant_id", "driver_id" });

        migrationBuilder.CreateIndex(
            name: "ix_shifts_tenant_id_line_id",
            table: "shifts",
            columns: new[] { "tenant_id", "line_id" });

        migrationBuilder.CreateIndex(
            name: "ix_shifts_tenant_id_started_at",
            table: "shifts",
            columns: new[] { "tenant_id", "started_at" });

        migrationBuilder.CreateIndex(
            name: "ix_trips_shift_id_open",
            table: "trips",
            column: "shift_id",
            unique: true,
            filter: "ended_at IS NULL");

        migrationBuilder.CreateIndex(
            name: "ix_trips_shift_id_sequence",
            table: "trips",
            columns: new[] { "shift_id", "sequence" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_trips_tenant_id_route_id",
            table: "trips",
            columns: new[] { "tenant_id", "route_id" });

        migrationBuilder.CreateIndex(
            name: "ix_trips_tenant_id_shift_id",
            table: "trips",
            columns: new[] { "tenant_id", "shift_id" });

        migrationBuilder.EnableTenantRls("shifts");
        migrationBuilder.EnableTenantRls("trips");
        migrationBuilder.EnableTenantRls("occupancy_reports");
        migrationBuilder.CreateOpenTripRequiresActiveShiftTriggers(DatabaseErrorCodes.ShiftClosed);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "occupancy_reports");

        migrationBuilder.DropTable(
            name: "trips");

        migrationBuilder.DropTable(
            name: "shifts");

        migrationBuilder.DropOpenTripRequiresActiveShiftTriggers();

        migrationBuilder.DropUniqueConstraint(
            name: "ak_drivers_tenant_id_id",
            table: "drivers");

        migrationBuilder.DropUniqueConstraint(
            name: "ak_buses_tenant_id_id",
            table: "buses");
    }
}
