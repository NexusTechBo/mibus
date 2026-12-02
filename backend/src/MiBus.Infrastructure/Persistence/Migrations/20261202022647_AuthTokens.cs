using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class AuthTokens : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "refresh_tokens",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                family_id = table.Column<Guid>(type: "uuid", nullable: false),
                subject_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                subject_id = table.Column<Guid>(type: "uuid", nullable: false),
                tenant_id = table.Column<Guid>(type: "uuid", nullable: true),
                token_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                device_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                security_stamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                absolute_expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                replaced_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                rotated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_refresh_tokens", x => x.id);
                table.CheckConstraint("ck_refresh_tokens_expiry", "expires_at <= absolute_expires_at");
                table.CheckConstraint("ck_refresh_tokens_subject_type", "subject_type IN ('User', 'Driver')");
                table.CheckConstraint("ck_refresh_tokens_token_hash", "octet_length(token_hash) = 32");
                table.ForeignKey(
                    name: "fk_refresh_tokens_tenants_tenant_id",
                    column: x => x.tenant_id,
                    principalTable: "tenants",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "user_recovery_codes",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                code_hash = table.Column<byte[]>(type: "bytea", nullable: false),
                used_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_recovery_codes", x => x.id);
                table.CheckConstraint("ck_user_recovery_codes_code_hash", "octet_length(code_hash) = 32");
                table.ForeignKey(
                    name: "fk_user_recovery_codes_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_refresh_tokens_family_id",
            table: "refresh_tokens",
            column: "family_id");

        migrationBuilder.CreateIndex(
            name: "ix_refresh_tokens_subject_type_subject_id",
            table: "refresh_tokens",
            columns: new[] { "subject_type", "subject_id" });

        migrationBuilder.CreateIndex(
            name: "ix_refresh_tokens_tenant_id",
            table: "refresh_tokens",
            column: "tenant_id");

        migrationBuilder.CreateIndex(
            name: "ix_refresh_tokens_token_hash",
            table: "refresh_tokens",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_recovery_codes_user_id",
            table: "user_recovery_codes",
            column: "user_id");

        migrationBuilder.EnablePlatformOnlyRls(
            "refresh_tokens",
            PlatformTablePrivileges.Select | PlatformTablePrivileges.Insert,
            "replaced_by_id",
            "rotated_at",
            "revoked_at");
        migrationBuilder.EnablePlatformOnlyRls(
            "user_recovery_codes",
            PlatformTablePrivileges.Select | PlatformTablePrivileges.Insert | PlatformTablePrivileges.Delete,
            "used_at");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "refresh_tokens");

        migrationBuilder.DropTable(
            name: "user_recovery_codes");
    }
}
