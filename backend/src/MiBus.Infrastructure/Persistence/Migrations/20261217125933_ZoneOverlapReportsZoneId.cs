using MiBus.Domain.Zones;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MiBus.Infrastructure.Persistence.Migrations;

public partial class ZoneOverlapReportsZoneId : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.ReplaceZoneOverlapFunction(DatabaseErrorCodes.ZoneOverlap, Zone.MaxOverlapM2, reportZoneId: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.ReplaceZoneOverlapFunction(DatabaseErrorCodes.ZoneOverlap, Zone.MaxOverlapM2, reportZoneId: false);
}
