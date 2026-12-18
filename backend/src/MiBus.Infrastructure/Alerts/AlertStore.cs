using MiBus.Application.Alerts;
using MiBus.Domain.Alerts;
using MiBus.Infrastructure.Persistence;
using Npgsql;
using NpgsqlTypes;

namespace MiBus.Infrastructure.Alerts;

internal sealed class AlertStore(MiBusDbContext db) : IAlertStore
{
    public const string OpenSql = """
        INSERT INTO alerts (id, tenant_id, line_id, bus_id, driver_id, shift_id, trip_id, direction, type, started_at, opened_at,
                            peak_off_route_m, stopped_progress_m, landmark_name, geom, created_at, updated_at)
        SELECT @id, app_tenant_id(), @line_id, @bus_id, @driver_id, @shift_id, @trip_id, @direction, @type, @started_at, @opened_at,
               @peak_off_route_m, @stopped_progress_m, @landmark_name, @geom, @opened_at, @opened_at
        WHERE EXISTS (SELECT 1 FROM shifts s WHERE s.id = @shift_id AND s.status = 'Active')
        ON CONFLICT (shift_id, type) WHERE closed_at IS NULL DO NOTHING
        """;

    public async Task<bool> TryOpenAsync(Alert alert, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(alert);
        return await db.WithConnectionAsync(async connection =>
        {
            await using var command = new NpgsqlCommand(OpenSql, connection);
            command.Parameters.AddWithValue("id", alert.Id);
            command.Parameters.AddWithValue("line_id", alert.LineId);
            command.Parameters.AddWithValue("bus_id", alert.BusId);
            command.Parameters.AddWithValue("driver_id", alert.DriverId);
            command.Parameters.AddWithValue("shift_id", alert.ShiftId);
            command.Parameters.Add(Nullable("trip_id", NpgsqlDbType.Uuid, alert.TripId));
            command.Parameters.Add(Nullable("direction", NpgsqlDbType.Varchar, alert.Direction?.ToString()));
            command.Parameters.AddWithValue("type", alert.Type.ToString());
            command.Parameters.AddWithValue("started_at", alert.StartedAt.ToUniversalTime());
            command.Parameters.AddWithValue("opened_at", alert.OpenedAt.ToUniversalTime());
            command.Parameters.Add(Nullable("peak_off_route_m", NpgsqlDbType.Integer, alert.PeakOffRouteM));
            command.Parameters.Add(Nullable("stopped_progress_m", NpgsqlDbType.Integer, alert.StoppedProgressM));
            command.Parameters.Add(Nullable("landmark_name", NpgsqlDbType.Varchar, alert.LandmarkName));
            command.Parameters.Add(Nullable("geom", NpgsqlDbType.Geometry, alert.Location));
            return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
        }, cancellationToken);
    }

    private static NpgsqlParameter Nullable(string name, NpgsqlDbType type, object? value) =>
        new(name, type) { Value = value ?? DBNull.Value };
}
