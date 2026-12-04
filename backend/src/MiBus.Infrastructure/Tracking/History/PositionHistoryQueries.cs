using System.Data;
using MiBus.Application.Tracking.History;
using MiBus.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace MiBus.Infrastructure.Tracking.History;

internal sealed class PositionHistoryQueries(MiBusDbContext db) : IPositionHistory
{
    public const string LastActivitySql = """
        SELECT p.shift_id, max(p.recorded_at), max(p.received_at)
        FROM positions p
        WHERE p.tenant_id = app_tenant_id() AND p.shift_id = ANY (@shift_ids) AND p.recorded_at >= @recorded_since
        GROUP BY p.shift_id
        """;

    public const string TripLengthSql = """
        SELECT COALESCE(ST_Length(ST_Simplify(ST_Transform(ST_MakeLine(p.geom ORDER BY p.recorded_at), 32719), @tolerance)), 0)
        FROM positions p
        WHERE p.tenant_id = app_tenant_id() AND p.trip_id = @trip_id AND p.recorded_at BETWEEN @from AND @to
        """;

    public async Task<IReadOnlyDictionary<Guid, ShiftActivity>> LastActivityAsync(
        IReadOnlyCollection<Guid> shiftIds,
        DateTimeOffset recordedSince,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shiftIds);
        if (shiftIds.Count == 0)
        {
            return new Dictionary<Guid, ShiftActivity>();
        }

        return await WithConnectionAsync(async connection =>
        {
            await using var command = new NpgsqlCommand(LastActivitySql, connection);
            command.Parameters.Add(new NpgsqlParameter("shift_ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = shiftIds.ToArray() });
            command.Parameters.AddWithValue("recorded_since", recordedSince.ToUniversalTime());
            var activity = new Dictionary<Guid, ShiftActivity>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                activity[reader.GetGuid(0)] = new ShiftActivity(
                    reader.GetFieldValue<DateTimeOffset>(1),
                    reader.GetFieldValue<DateTimeOffset>(2));
            }

            return activity;
        }, cancellationToken);
    }

    public async Task<double> MeasureTripAsync(
        Guid tripId,
        DateTimeOffset from,
        DateTimeOffset to,
        double simplifyToleranceM,
        CancellationToken cancellationToken)
    {
        return await WithConnectionAsync(async connection =>
        {
            await using var command = new NpgsqlCommand(TripLengthSql, connection);
            command.Parameters.AddWithValue("trip_id", tripId);
            command.Parameters.AddWithValue("from", from.ToUniversalTime());
            command.Parameters.AddWithValue("to", to.ToUniversalTime());
            command.Parameters.AddWithValue("tolerance", simplifyToleranceM);
            var result = await command.ExecuteScalarAsync(cancellationToken);
            return result is double length && double.IsFinite(length) ? length : 0;
        }, cancellationToken);
    }

    private async Task<T> WithConnectionAsync<T>(Func<NpgsqlConnection, Task<T>> query, CancellationToken cancellationToken)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            return await query(connection);
        }
        finally
        {
            if (opened)
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }
}
