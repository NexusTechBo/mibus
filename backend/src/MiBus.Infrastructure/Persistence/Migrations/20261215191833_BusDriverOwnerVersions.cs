using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class BusDriverOwnerVersions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            table: "owners",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);

        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            table: "drivers",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);

        migrationBuilder.AddColumn<uint>(
            name: "xmin",
            table: "buses",
            type: "xid",
            rowVersion: true,
            nullable: false,
            defaultValue: 0u);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "xmin",
            table: "owners");

        migrationBuilder.DropColumn(
            name: "xmin",
            table: "drivers");

        migrationBuilder.DropColumn(
            name: "xmin",
            table: "buses");
    }
}
