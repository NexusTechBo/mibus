using MiBus.Application.Platform.Maintenance;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.Infrastructure.Persistence;

internal sealed class PositionPartitionMaintenance(IServiceProvider services) : IPositionPartitionMaintenance
{
    private const string Sql = $"SELECT action, partition_name FROM {PositionPartitions.MaintenanceFunction}(@months_ahead, @retention_days)";

    public async Task<IReadOnlyList<PartitionChange>> MaintainAsync(int monthsAhead, int retentionDays, CancellationToken cancellationToken)
    {
        var dataSource = services.GetRequiredKeyedService<NpgsqlDataSource>(MiBusDataSources.PlatformKey);
        await using var command = dataSource.CreateCommand(Sql);
        command.Parameters.AddWithValue("months_ahead", monthsAhead);
        command.Parameters.AddWithValue("retention_days", retentionDays);
        var changes = new List<PartitionChange>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            changes.Add(new PartitionChange(reader.GetString(0), reader.GetString(1)));
        }

        return changes;
    }
}
