using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class InitialSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterDatabase()
            .Annotation("Npgsql:PostgresExtension:postgis", ",,");

        migrationBuilder.CreateTable(
            name: "tenants",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                slug = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_tenants", x => x.id);
                table.CheckConstraint("ck_tenants_status", "status IN ('Active', 'Suspended')");
            });

        migrationBuilder.CreateTable(
            name: "audit_logs",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                actor_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                actor_id = table.Column<Guid>(type: "uuid", nullable: true),
                action = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                entity = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                entity_id = table.Column<Guid>(type: "uuid", nullable: true),
                data = table.Column<string>(type: "jsonb", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_logs", x => x.id);
                table.CheckConstraint("ck_audit_logs_actor_type", "actor_type IN ('User', 'Driver', 'System')");
                table.ForeignKey(
                    name: "fk_audit_logs_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "drivers",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                full_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                ci = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                license_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                license_category = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                license_expires_on = table.Column<DateOnly>(type: "date", nullable: false),
                pin_hash = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                device_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                device_model = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                device_bound_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                failed_login_count = table.Column<int>(type: "integer", nullable: false),
                lockout_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                security_stamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                last_login_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_drivers", x => x.id);
                table.CheckConstraint("ck_drivers_failed_login_count", "failed_login_count >= 0");
                table.CheckConstraint("ck_drivers_status", "status IN ('Active', 'Suspended')");
                table.ForeignKey(
                    name: "fk_drivers_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "lines",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                code = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                color = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                active = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_lines", x => x.id);
                table.UniqueConstraint("ak_lines_tenant_id_id", x => new { x.tenant_id, x.id });
                table.ForeignKey(
                    name: "fk_lines_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "owners",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                full_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                ci = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                phone = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_owners", x => x.id);
                table.UniqueConstraint("ak_owners_tenant_id_id", x => new { x.tenant_id, x.id });
                table.ForeignKey(
                    name: "fk_owners_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "users",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                full_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                password_hash = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                must_change_password = table.Column<bool>(type: "boolean", nullable: false),
                totp_secret_enc = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                totp_enabled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                totp_last_step = table.Column<long>(type: "bigint", nullable: true),
                role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                failed_login_count = table.Column<int>(type: "integer", nullable: false),
                lockout_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                security_stamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                last_login_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
                table.CheckConstraint("ck_users_failed_login_count", "failed_login_count >= 0");
                table.CheckConstraint("ck_users_platform_admin_without_tenant", "(role = 'PlatformAdmin') = (tenant_id IS NULL)");
                table.CheckConstraint("ck_users_role", "role IN ('PlatformAdmin', 'TenantAdmin', 'TenantOperator')");
                table.CheckConstraint("ck_users_status", "status IN ('Active', 'Disabled')");
                table.ForeignKey(
                    name: "fk_users_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "buses",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                line_id = table.Column<Guid>(type: "uuid", nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: true),
                plate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                internal_number = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                vehicle_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                capacity = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_buses", x => x.id);
                table.CheckConstraint("ck_buses_capacity", "capacity BETWEEN 1 AND 100");
                table.CheckConstraint("ck_buses_status", "status IN ('Active', 'Workshop', 'Retired')");
                table.CheckConstraint("ck_buses_vehicle_type", "vehicle_type IN ('Micro', 'Minibus', 'Trufi')");
                table.ForeignKey(
                    name: "fk_buses_lines_tenant_id_line_id",
                    columns: x => new { x.tenant_id, x.line_id },
                    principalTable: "lines",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_buses_owners_tenant_id_owner_id",
                    columns: x => new { x.tenant_id, x.owner_id },
                    principalTable: "owners",
                    principalColumns: new[] { "tenant_id", "id" },
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_buses_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_audit_logs_tenant_id_created_at",
            table: "audit_logs",
            columns: new[] { "tenant_id", "created_at" });

        migrationBuilder.CreateIndex(
            name: "ix_buses_plate",
            table: "buses",
            column: "plate",
            unique: true,
            filter: "status <> 'Retired'");

        migrationBuilder.CreateIndex(
            name: "ix_buses_tenant_id_line_id_internal_number",
            table: "buses",
            columns: new[] { "tenant_id", "line_id", "internal_number" },
            unique: true,
            filter: "status <> 'Retired'");

        migrationBuilder.CreateIndex(
            name: "ix_buses_tenant_id_owner_id",
            table: "buses",
            columns: new[] { "tenant_id", "owner_id" });

        migrationBuilder.CreateIndex(
            name: "ix_drivers_device_id",
            table: "drivers",
            column: "device_id");

        migrationBuilder.CreateIndex(
            name: "ix_drivers_tenant_id_ci",
            table: "drivers",
            columns: new[] { "tenant_id", "ci" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_lines_tenant_id_code",
            table: "lines",
            columns: new[] { "tenant_id", "code" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_owners_tenant_id_ci",
            table: "owners",
            columns: new[] { "tenant_id", "ci" },
            unique: true,
            filter: "ci IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_tenants_slug",
            table: "tenants",
            column: "slug",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_users_email",
            table: "users",
            column: "email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_users_tenant_id",
            table: "users",
            column: "tenant_id");

        migrationBuilder.CreateTenantFunction();

        migrationBuilder.EnableTenantSelfRls("tenants");
        migrationBuilder.EnableTenantRls("lines");
        migrationBuilder.EnableTenantRls("users");
        migrationBuilder.EnableTenantRls("owners");
        migrationBuilder.EnableTenantRls("buses");
        migrationBuilder.EnableTenantRls("drivers");
        migrationBuilder.EnableTenantRls("audit_logs", TenantTableAccess.AppendOnly);

        migrationBuilder.GrantPlatformReadUpdate("tenants", "name", "status", "updated_at");
        migrationBuilder.GrantPlatformReadUpdate(
            "users",
            "status",
            "failed_login_count",
            "lockout_until",
            "last_login_at",
            "password_hash",
            "must_change_password",
            "security_stamp",
            "totp_secret_enc",
            "totp_enabled_at",
            "totp_last_step",
            "full_name",
            "updated_at");
        migrationBuilder.GrantPlatformReadUpdate(
            "drivers",
            "failed_login_count",
            "lockout_until",
            "last_login_at",
            "pin_hash",
            "device_id",
            "device_model",
            "device_bound_at",
            "security_stamp",
            "updated_at");
        migrationBuilder.GrantPlatformInsert("audit_logs");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "audit_logs");

        migrationBuilder.DropTable(
            name: "buses");

        migrationBuilder.DropTable(
            name: "drivers");

        migrationBuilder.DropTable(
            name: "users");

        migrationBuilder.DropTable(
            name: "lines");

        migrationBuilder.DropTable(
            name: "owners");

        migrationBuilder.DropTable(
            name: "tenants");

        migrationBuilder.DropTenantFunction();

        migrationBuilder.AlterDatabase()
            .OldAnnotation("Npgsql:PostgresExtension:postgis", ",,");
    }
}
