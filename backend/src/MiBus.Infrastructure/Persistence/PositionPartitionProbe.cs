using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.Infrastructure.Persistence;

public sealed class PositionPartitionProbe([FromKeyedServices(MiBusDataSources.AppKey)] NpgsqlDataSource dataSource)
{
    public static string PartitionName(DateTimeOffset month) =>
        "positions_p" + month.UtcDateTime.ToString("yyyy_MM", CultureInfo.InvariantCulture);

    public static string NextMonthPartition(DateTimeOffset now)
    {
        var utc = now.UtcDateTime;
        return PartitionName(new DateTimeOffset(utc.Year, utc.Month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(1));
    }

    public async Task<bool> NextMonthExistsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT to_regclass(@name) IS NOT NULL");
        command.Parameters.AddWithValue("name", "public." + NextMonthPartition(now));
        return (bool)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
