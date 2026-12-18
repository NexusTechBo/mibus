using MiBus.Application.Tracking.History;
using MiBus.Domain.Alerts;
using MiBus.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;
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

    public const string TripMetricsSql = """
        WITH p AS MATERIALIZED (
            SELECT p.geom, p.recorded_at, p.progress_m, p.off_route_m <= @on_route_max_m AS on_route
            FROM positions p
            WHERE p.tenant_id = app_tenant_id() AND p.trip_id = @trip_id AND p.recorded_at BETWEEN @from AND @to
        ),
        below AS (
            SELECT min(p.recorded_at) AS first_at
            FROM p
            WHERE p.on_route AND p.progress_m < @midpoint_m
        )
        SELECT count(p.recorded_at)::int,
               COALESCE(ST_Length(ST_Simplify(ST_Transform(ST_MakeLine(p.geom ORDER BY p.recorded_at), 32719), @tolerance)), 0),
               COALESCE(max(p.progress_m) FILTER (WHERE p.on_route) - min(p.progress_m) FILTER (WHERE p.on_route), 0),
               min(p.recorded_at) FILTER (WHERE p.on_route AND p.progress_m >= @midpoint_m AND p.recorded_at > b.first_at)
        FROM below b
        LEFT JOIN p ON true
        """;

    public const string ShiftTrackSql = """
        WITH track AS (
            SELECT count(*)::int AS point_count, ST_Transform(ST_MakeLine(p.geom ORDER BY p.recorded_at), 32719) AS line
            FROM positions p
            WHERE p.tenant_id = app_tenant_id() AND p.shift_id = @shift_id AND p.recorded_at BETWEEN @from AND @to
        )
        SELECT t.point_count,
               CASE WHEN t.point_count >= 2 AND ST_Length(t.line) > 0
                    THEN ST_AsBinary(ST_Transform(ST_Simplify(t.line, @tolerance, true), 4326))
               END
        FROM track t
        """;

    public const string TripTrackSql = """
        WITH track AS (
            SELECT count(*)::int AS point_count, ST_Transform(ST_MakeLine(p.geom ORDER BY p.recorded_at), 32719) AS line
            FROM positions p
            WHERE p.tenant_id = app_tenant_id() AND p.trip_id = @trip_id AND p.shift_id = @shift_id AND p.recorded_at BETWEEN @from AND @to
        )
        SELECT t.point_count,
               CASE WHEN t.point_count >= 2 AND ST_Length(t.line) > 0
                    THEN ST_AsBinary(ST_Transform(ST_Simplify(t.line, @tolerance, true), 4326))
               END
        FROM track t
        """;

    public const string TripConditionsSql = """
        WITH recent AS MATERIALIZED (
            SELECT p.trip_id, p.recorded_at, p.progress_m, p.off_route_m
            FROM positions p
            WHERE p.tenant_id = app_tenant_id() AND p.trip_id = ANY (@trip_ids) AND p.recorded_at BETWEEN @since AND @until
        ),
        latest AS (
            SELECT DISTINCT ON (r.trip_id) r.trip_id, r.recorded_at, r.progress_m, r.off_route_m
            FROM recent r
            ORDER BY r.trip_id, r.recorded_at DESC
        ),
        marks AS (
            SELECT r.trip_id,
                   max(r.recorded_at) FILTER (WHERE r.off_route_m IS NULL OR r.off_route_m <= @off_route_m) AS last_not_outside_at,
                   max(r.recorded_at) FILTER (WHERE r.off_route_m IS NULL OR r.off_route_m > @off_route_m) AS last_not_inside_at,
                   max(r.recorded_at) FILTER (WHERE r.off_route_m IS NULL OR r.off_route_m > @off_route_m
                                                OR r.progress_m IS NULL OR l.progress_m IS NULL
                                                OR abs(r.progress_m - l.progress_m) > @stopped_tolerance_m) AS last_moving_at
            FROM recent r
            JOIN latest l ON l.trip_id = r.trip_id
            GROUP BY r.trip_id
        )
        SELECT l.trip_id, l.recorded_at, l.progress_m, l.off_route_m,
               min(r.recorded_at) FILTER (WHERE r.recorded_at > COALESCE(m.last_not_outside_at, '-infinity')),
               max(r.off_route_m) FILTER (WHERE r.recorded_at > COALESCE(m.last_not_outside_at, '-infinity')),
               min(r.recorded_at) FILTER (WHERE r.recorded_at > COALESCE(m.last_not_inside_at, '-infinity')),
               min(r.recorded_at) FILTER (WHERE r.recorded_at > COALESCE(m.last_moving_at, '-infinity'))
        FROM latest l
        JOIN marks m ON m.trip_id = l.trip_id
        JOIN recent r ON r.trip_id = l.trip_id
        GROUP BY l.trip_id, l.recorded_at, l.progress_m, l.off_route_m, m.last_not_outside_at, m.last_not_inside_at, m.last_moving_at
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

        return await db.WithConnectionAsync(async connection =>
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

    public async Task<RecordedTripMetrics> MeasureTripAsync(TripMeasurementQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await db.WithConnectionAsync(async connection =>
        {
            await using var command = new NpgsqlCommand(TripMetricsSql, connection);
            command.Parameters.AddWithValue("trip_id", query.TripId);
            command.Parameters.AddWithValue("from", query.From.ToUniversalTime());
            command.Parameters.AddWithValue("to", query.To.ToUniversalTime());
            command.Parameters.AddWithValue("tolerance", query.SimplifyToleranceM);
            command.Parameters.AddWithValue("on_route_max_m", query.OnRouteMaxOffRouteM);
            command.Parameters.AddWithValue("midpoint_m", query.MidpointM);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return RecordedTripMetrics.Empty;
            }

            var length = reader.GetDouble(1);
            return new RecordedTripMetrics(
                reader.GetInt32(0),
                double.IsFinite(length) ? length : 0,
                reader.GetInt32(2),
                await reader.IsDBNullAsync(3, cancellationToken) ? null : reader.GetFieldValue<DateTimeOffset>(3));
        }, cancellationToken);
    }

    public async Task<RecordedTrack> ReadTrackAsync(TrackSelection selection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selection);
        return await db.WithConnectionAsync(async connection =>
        {
            await using var command = new NpgsqlCommand(selection.TripId is null ? ShiftTrackSql : TripTrackSql, connection);
            command.Parameters.AddWithValue("shift_id", selection.ShiftId);
            if (selection.TripId is { } tripId)
            {
                command.Parameters.AddWithValue("trip_id", tripId);
            }

            command.Parameters.AddWithValue("from", selection.From.ToUniversalTime());
            command.Parameters.AddWithValue("to", selection.To.ToUniversalTime());
            command.Parameters.AddWithValue("tolerance", selection.SimplifyToleranceM);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return RecordedTrack.Empty;
            }

            var pointCount = reader.GetInt32(0);
            var line = await reader.IsDBNullAsync(1, cancellationToken)
                ? null
                : new WKBReader().Read(reader.GetFieldValue<byte[]>(1)) as LineString;
            return new RecordedTrack(pointCount, line);
        }, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, TripConditions>> RecentTripConditionsAsync(
        TripConditionQuery query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.TripIds.Count == 0)
        {
            return new Dictionary<Guid, TripConditions>();
        }

        return await db.WithConnectionAsync(async connection =>
        {
            await using var command = new NpgsqlCommand(TripConditionsSql, connection);
            command.Parameters.Add(new NpgsqlParameter("trip_ids", NpgsqlDbType.Array | NpgsqlDbType.Uuid) { Value = query.TripIds.ToArray() });
            command.Parameters.AddWithValue("since", query.Since.ToUniversalTime());
            command.Parameters.AddWithValue("until", query.Until.ToUniversalTime());
            command.Parameters.AddWithValue("off_route_m", query.OffRouteM);
            command.Parameters.AddWithValue("stopped_tolerance_m", query.StoppedToleranceM);
            var conditions = new Dictionary<Guid, TripConditions>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var tripId = reader.GetGuid(0);
                conditions[tripId] = new TripConditions(
                    tripId,
                    reader.GetFieldValue<DateTimeOffset>(1),
                    await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetInt32(2),
                    await reader.IsDBNullAsync(3, cancellationToken) ? null : reader.GetInt32(3),
                    await reader.IsDBNullAsync(4, cancellationToken) ? null : reader.GetFieldValue<DateTimeOffset>(4),
                    await reader.IsDBNullAsync(5, cancellationToken) ? null : reader.GetInt32(5),
                    await reader.IsDBNullAsync(6, cancellationToken) ? null : reader.GetFieldValue<DateTimeOffset>(6),
                    await reader.IsDBNullAsync(7, cancellationToken) ? null : reader.GetFieldValue<DateTimeOffset>(7));
            }

            return conditions;
        }, cancellationToken);
    }
}
