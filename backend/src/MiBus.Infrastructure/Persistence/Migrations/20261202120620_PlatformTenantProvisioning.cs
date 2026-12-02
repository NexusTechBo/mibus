using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class PlatformTenantProvisioning : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.GrantPlatformInsert("tenants", "status = 'Active'");
        migrationBuilder.GrantPlatformInsert("users", "role <> 'PlatformAdmin' AND tenant_id IS NOT NULL");
        migrationBuilder.EnablePlatformAdminBootstrap();
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DisablePlatformAdminBootstrap();
        migrationBuilder.RevokePlatformInsert("users");
        migrationBuilder.RevokePlatformInsert("tenants");
    }
}
