using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class PlatformTenantProvisioning : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.GrantPlatformInsert("tenants");
        migrationBuilder.GrantPlatformInsert("users");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.RevokePlatformInsert("users");
        migrationBuilder.RevokePlatformInsert("tenants");
    }
}
