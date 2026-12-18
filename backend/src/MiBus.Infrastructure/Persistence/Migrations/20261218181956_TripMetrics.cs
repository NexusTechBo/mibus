using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class TripMetrics : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_trips_pending_distance",
            table: "trips");

        migrationBuilder.DropIndex(
            name: "ix_trips_tenant_id_route_id",
            table: "trips");

        migrationBuilder.AddColumn<bool>(
            name: "completed",
            table: "trips",
            type: "boolean",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "covered_m",
            table: "trips",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "measured_at",
            table: "trips",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "mid_crossed_at",
            table: "trips",
            type: "timestamp with time zone",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "ix_trips_pending_metrics",
            table: "trips",
            columns: new[] { "tenant_id", "ended_at" },
            filter: "measured_at IS NULL AND ended_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_trips_tenant_id_route_id_started_at",
            table: "trips",
            columns: new[] { "tenant_id", "route_id", "started_at" });

        migrationBuilder.CreateIndex(
            name: "ix_trips_tenant_id_started_at",
            table: "trips",
            columns: new[] { "tenant_id", "started_at" });

        migrationBuilder.AddCheckConstraint(
            name: "ck_trips_covered_m",
            table: "trips",
            sql: "covered_m IS NULL OR covered_m >= 0");

        migrationBuilder.AddCheckConstraint(
            name: "ck_trips_measured",
            table: "trips",
            sql: "measured_at IS NULL OR (ended_at IS NOT NULL AND distance_m IS NOT NULL AND (covered_m IS NULL) = (completed IS NULL))");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_trips_pending_metrics",
            table: "trips");

        migrationBuilder.DropIndex(
            name: "ix_trips_tenant_id_route_id_started_at",
            table: "trips");

        migrationBuilder.DropIndex(
            name: "ix_trips_tenant_id_started_at",
            table: "trips");

        migrationBuilder.DropCheckConstraint(
            name: "ck_trips_covered_m",
            table: "trips");

        migrationBuilder.DropCheckConstraint(
            name: "ck_trips_measured",
            table: "trips");

        migrationBuilder.DropColumn(
            name: "completed",
            table: "trips");

        migrationBuilder.DropColumn(
            name: "covered_m",
            table: "trips");

        migrationBuilder.DropColumn(
            name: "measured_at",
            table: "trips");

        migrationBuilder.DropColumn(
            name: "mid_crossed_at",
            table: "trips");

        migrationBuilder.CreateIndex(
            name: "ix_trips_pending_distance",
            table: "trips",
            columns: new[] { "tenant_id", "ended_at" },
            filter: "distance_m IS NULL AND ended_at IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_trips_tenant_id_route_id",
            table: "trips",
            columns: new[] { "tenant_id", "route_id" });
    }
}
