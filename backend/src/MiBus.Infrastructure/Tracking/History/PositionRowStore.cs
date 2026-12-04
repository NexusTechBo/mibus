using MiBus.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;

namespace MiBus.Infrastructure.Tracking.History;

internal sealed record RowByRowResult(int Written, int Rejected, PostgresException? FirstError);

internal interface IPositionRowStore
{
    Task<int> InsertAsync(IReadOnlyList<PositionRow> rows, CancellationToken cancellationToken);

    Task<RowByRowResult> InsertEachAsync(IReadOnlyList<PositionRow> rows, CancellationToken cancellationToken);
}

internal sealed class NpgsqlPositionRowStore(IServiceProvider services) : IPositionRowStore
{
    private const string SetTenantSql = $"SELECT set_config('{DatabaseRoles.TenantSetting}', @tenant_id, true)";

    private const string InsertSql = """
        INSERT INTO positions (tenant_id, bus_id, shift_id, trip_id, recorded_at, received_at, geom,
                               speed_kmh, heading, accuracy_m, progress_m, off_route_m)
        SELECT u.tenant_id, u.bus_id, u.shift_id, u.trip_id, u.recorded_at, u.received_at,
               ST_SetSRID(ST_MakePoint(u.lng, u.lat), 4326), u.speed_kmh, u.heading, u.accuracy_m, u.progress_m, u.off_route_m
        FROM unnest(@tenant_ids, @bus_ids, @shift_ids, @trip_ids, @recorded_ats, @received_ats, @lats, @lngs,
                    @speeds, @headings, @accuracies, @progresses, @off_routes)
             AS u(tenant_id, bus_id, shift_id, trip_id, recorded_at, received_at, lat, lng,
                  speed_kmh, heading, accuracy_m, progress_m, off_route_m)
        ON CONFLICT (bus_id, recorded_at) DO NOTHING
        """;

    private NpgsqlDataSource? _dataSource;

    private NpgsqlDataSource DataSource =>
        _dataSource ??= services.GetRequiredKeyedService<NpgsqlDataSource>(MiBusDataSources.AppKey);

    public async Task<int> InsertAsync(IReadOnlyList<PositionRow> rows, CancellationToken cancellationToken)
    {
        await using var connection = await DataSource.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        var written = 0;
        foreach (var tenant in rows.GroupBy(row => row.TenantId))
        {
            written += await InsertTenantAsync(connection, transaction, tenant.Key, [.. tenant], cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return written;
    }

    public async Task<RowByRowResult> InsertEachAsync(IReadOnlyList<PositionRow> rows, CancellationToken cancellationToken)
    {
        await using var connection = await DataSource.OpenConnectionAsync(cancellationToken);
        var written = 0;
        var rejected = 0;
        PostgresException? firstError = null;
        foreach (var row in rows)
        {
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            try
            {
                written += await InsertTenantAsync(connection, transaction, row.TenantId, [row], cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (PostgresException exception) when (!PositionWriteErrors.IsTransient(exception))
            {
                await transaction.RollbackAsync(cancellationToken);
                rejected++;
                firstError ??= exception;
            }
        }

        return new RowByRowResult(written, rejected, firstError);
    }

    private static async Task<int> InsertTenantAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid tenantId,
        IReadOnlyList<PositionRow> rows,
        CancellationToken cancellationToken)
    {
        await using (var setTenant = new NpgsqlCommand(SetTenantSql, connection, transaction))
        {
            setTenant.Parameters.AddWithValue("tenant_id", tenantId.ToString());
            await setTenant.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var insert = new NpgsqlCommand(InsertSql, connection, transaction);
        Add(insert, "tenant_ids", NpgsqlDbType.Uuid, rows.Select(row => row.TenantId).ToArray());
        Add(insert, "bus_ids", NpgsqlDbType.Uuid, rows.Select(row => row.BusId).ToArray());
        Add(insert, "shift_ids", NpgsqlDbType.Uuid, rows.Select(row => row.ShiftId).ToArray());
        Add(insert, "trip_ids", NpgsqlDbType.Uuid, rows.Select(row => row.TripId).ToArray());
        Add(insert, "recorded_ats", NpgsqlDbType.TimestampTz, rows.Select(row => row.RecordedAt.ToUniversalTime()).ToArray());
        Add(insert, "received_ats", NpgsqlDbType.TimestampTz, rows.Select(row => row.ReceivedAt.ToUniversalTime()).ToArray());
        Add(insert, "lats", NpgsqlDbType.Double, rows.Select(row => row.Lat).ToArray());
        Add(insert, "lngs", NpgsqlDbType.Double, rows.Select(row => row.Lng).ToArray());
        Add(insert, "speeds", NpgsqlDbType.Real, rows.Select(row => row.SpeedKmh).ToArray());
        Add(insert, "headings", NpgsqlDbType.Real, rows.Select(row => row.Heading).ToArray());
        Add(insert, "accuracies", NpgsqlDbType.Real, rows.Select(row => row.AccuracyM).ToArray());
        Add(insert, "progresses", NpgsqlDbType.Integer, rows.Select(row => row.ProgressM).ToArray());
        Add(insert, "off_routes", NpgsqlDbType.Integer, rows.Select(row => row.OffRouteM).ToArray());
        return await insert.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void Add<T>(NpgsqlCommand command, string name, NpgsqlDbType elementType, T[] values) =>
        command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Array | elementType) { Value = values });
}

internal static class PositionWriteErrors
{
    private static readonly string[] TransientClasses = ["08", "53", "57P0"];

    private static readonly string[] TransientStates = ["40001", "40P01", "55P03"];

    public static bool IsRowError(PostgresException exception) =>
        exception.SqlState.StartsWith("22", StringComparison.Ordinal) || exception.SqlState.StartsWith("23", StringComparison.Ordinal);

    public static bool IsTransient(PostgresException exception) =>
        TransientStates.Contains(exception.SqlState, StringComparer.Ordinal)
        || TransientClasses.Any(prefix => exception.SqlState.StartsWith(prefix, StringComparison.Ordinal));
}
