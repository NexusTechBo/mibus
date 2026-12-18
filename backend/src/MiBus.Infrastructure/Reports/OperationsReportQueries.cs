using System.Data;
using MiBus.Application.Reports;
using MiBus.Domain;
using MiBus.Domain.Alerts;
using MiBus.Infrastructure.Persistence;
using Npgsql;
using NpgsqlTypes;

namespace MiBus.Infrastructure.Reports;

internal sealed class OperationsReportQueries(MiBusDbContext db) : IOperationsReportQueries
{
    public const string WorkMemory = "64MB";

    public const string TripsCte = """
        WITH t AS (
            SELECT t.shift_id, r.line_id, t.direction, t.distance_m, t.completed, t.measured_at, t.mid_crossed_at,
                   (t.started_at AT TIME ZONE @zone)::date AS local_day,
                   GREATEST(extract(epoch FROM COALESCE(t.ended_at, @now) - t.started_at) / 60, 0)::float8 AS minutes
            FROM trips t
            JOIN routes r ON r.tenant_id = app_tenant_id() AND r.id = t.route_id
            WHERE t.tenant_id = app_tenant_id() AND r.tenant_id = app_tenant_id()
              AND t.started_at >= @from AND t.started_at < @to
              AND (@line_id::uuid IS NULL OR r.line_id = @line_id::uuid)
        )
        """;

    public const int DayRow = 3;
    public const int BusRow = 5;
    public const int DriverRow = 6;
    public const int TotalRow = 7;

    public const string SummarySql = $"""
        {TripsCte},
        per_day AS (
            SELECT t.shift_id, t.local_day,
                   count(*) FILTER (WHERE t.completed)::int AS completed,
                   count(*) FILTER (WHERE NOT t.completed)::int AS incomplete,
                   count(*) FILTER (WHERE t.measured_at IS NULL AND t.distance_m IS NULL)::int AS unmeasured,
                   sum(t.minutes)::float8 AS minutes,
                   COALESCE(sum(t.distance_m), 0)::bigint AS distance_m,
                   count(*) FILTER (WHERE t.completed AND t.direction = 'Outbound')::int AS outbound_trips,
                   COALESCE(sum(t.minutes) FILTER (WHERE t.completed AND t.direction = 'Outbound'), 0)::float8 AS outbound_minutes,
                   count(*) FILTER (WHERE t.completed AND t.direction = 'Inbound')::int AS inbound_trips,
                   COALESCE(sum(t.minutes) FILTER (WHERE t.completed AND t.direction = 'Inbound'), 0)::float8 AS inbound_minutes
            FROM t
            GROUP BY t.shift_id, t.local_day
        ),
        per_shift AS (
            SELECT p.*, s.bus_id, s.driver_id
            FROM per_day p
            JOIN shifts s ON s.tenant_id = app_tenant_id() AND s.id = p.shift_id
        ),
        g AS (
            SELECT GROUPING(p.local_day, p.bus_id, p.driver_id)::int AS kind, p.local_day, p.bus_id, p.driver_id,
                   COALESCE(sum(p.completed), 0)::int AS completed, COALESCE(sum(p.incomplete), 0)::int AS incomplete,
                   COALESCE(sum(p.unmeasured), 0)::int AS unmeasured, COALESCE(sum(p.minutes), 0)::float8 AS minutes,
                   COALESCE(sum(p.distance_m), 0)::bigint AS distance_m,
                   count(DISTINCT p.shift_id)::int AS shifts, count(DISTINCT p.bus_id)::int AS buses,
                   count(DISTINCT p.driver_id)::int AS drivers,
                   (sum(p.outbound_minutes) / NULLIF(sum(p.outbound_trips), 0))::float8 AS avg_outbound,
                   (sum(p.inbound_minutes) / NULLIF(sum(p.inbound_trips), 0))::float8 AS avg_inbound,
                   array_agg(DISTINCT p.driver_id) AS driver_ids, array_agg(DISTINCT p.bus_id) AS bus_ids
            FROM per_shift p
            GROUP BY GROUPING SETS ((p.local_day), (p.bus_id), (p.driver_id), ())
        )
        SELECT g.kind, g.local_day, g.bus_id, g.driver_id,
               g.completed, g.incomplete, g.unmeasured, g.minutes, g.distance_m,
               g.shifts, g.buses, g.drivers, g.avg_outbound, g.avg_inbound,
               b.internal_number, b.plate, l.code,
               CASE WHEN g.kind = 5 THEN ARRAY(
                   SELECT d.full_name FROM drivers d
                   WHERE d.tenant_id = app_tenant_id() AND d.id = ANY (g.driver_ids) ORDER BY d.full_name) END,
               d.full_name,
               CASE WHEN g.kind = 6 THEN ARRAY(
                   SELECT bb.internal_number FROM buses bb
                   WHERE bb.tenant_id = app_tenant_id() AND bb.id = ANY (g.bus_ids)
                   ORDER BY length(bb.internal_number), bb.internal_number) END
        FROM g
        LEFT JOIN buses b ON g.kind = 5 AND b.tenant_id = app_tenant_id() AND b.id = g.bus_id
        LEFT JOIN lines l ON l.tenant_id = app_tenant_id() AND l.id = b.line_id
        LEFT JOIN drivers d ON g.kind = 6 AND d.tenant_id = app_tenant_id() AND d.id = g.driver_id
        """;

    public const string HeadwaysSql = $"""
        {TripsCte},
        crossings AS (
            SELECT t.line_id, t.direction, t.mid_crossed_at,
                   t.mid_crossed_at - lag(t.mid_crossed_at)
                       OVER (PARTITION BY t.line_id, t.direction, t.local_day ORDER BY t.mid_crossed_at) AS gap
            FROM t
            WHERE t.mid_crossed_at IS NOT NULL
        ),
        samples AS (
            SELECT c.line_id, c.direction,
                   width_bucket((c.mid_crossed_at AT TIME ZONE @zone)::time, @band_bounds) AS band,
                   (extract(epoch FROM c.gap) / 60)::float8 AS minutes
            FROM crossings c
            WHERE c.gap IS NOT NULL AND c.gap <= @max_gap
        ),
        medians AS (
            SELECT GROUPING(s.line_id)::int AS total, s.line_id, s.direction, s.band,
                   percentile_cont(0.5) WITHIN GROUP (ORDER BY s.minutes) AS median, count(*)::int AS samples
            FROM samples s
            GROUP BY GROUPING SETS ((s.line_id, s.direction, s.band), ())
        )
        SELECT m.total, m.line_id, l.code, m.direction, m.band, m.median, m.samples
        FROM medians m
        LEFT JOIN lines l ON l.tenant_id = app_tenant_id() AND l.id = m.line_id
        """;

    public const string AlertsSql = """
        WITH a AS (
            SELECT (a.opened_at AT TIME ZONE @zone)::date AS local_day, a.type, a.bus_id, a.driver_id, count(*)::int AS alerts
            FROM alerts a
            WHERE a.tenant_id = app_tenant_id() AND a.opened_at >= @from AND a.opened_at < @to
              AND (@line_id::uuid IS NULL OR a.line_id = @line_id::uuid)
            GROUP BY 1, 2, 3, 4
        )
        SELECT a.local_day, a.type, a.bus_id, b.internal_number, b.plate, l.code, a.driver_id, d.full_name, a.alerts
        FROM a
        JOIN buses b ON b.tenant_id = app_tenant_id() AND b.id = a.bus_id
        JOIN lines l ON l.tenant_id = app_tenant_id() AND l.id = b.line_id
        JOIN drivers d ON d.tenant_id = app_tenant_id() AND d.id = a.driver_id
        """;

    public async Task<OperationsData> ReadAsync(OperationsWindow window, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(window);
        return await db.WithConnectionAsync(async connection =>
        {
            await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
            await using (var memory = new NpgsqlCommand($"SET LOCAL work_mem = '{WorkMemory}'", connection))
            {
                await memory.ExecuteNonQueryAsync(cancellationToken);
            }

            var summary = await ReadListAsync(connection, SummarySql, window, ReadSummaryRow, cancellationToken);
            var headwayRows = await ReadListAsync(connection, HeadwaysSql, window, reader => (
                Total: reader.GetInt32(0) == 1,
                Band: reader.IsDBNull(4) ? (int?)null : reader.GetInt32(4),
                Median: reader.IsDBNull(5) ? (double?)null : reader.GetDouble(5),
                Row: reader.GetInt32(0) == 1 || reader.IsDBNull(4) || reader.GetInt32(4) < 1 || reader.GetInt32(4) > window.Bands.Count
                    ? null
                    : new HeadwayMedian(
                        reader.GetGuid(1),
                        reader.GetString(2),
                        Enum.Parse<Direction>(reader.GetString(3)),
                        reader.GetInt32(4),
                        reader.GetDouble(5),
                        reader.GetInt32(6))), cancellationToken);
            var alerts = await ReadListAsync(connection, AlertsSql, window, reader => new AlertCount(
                reader.GetFieldValue<DateOnly>(0),
                Enum.Parse<AlertType>(reader.GetString(1)),
                reader.GetGuid(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetGuid(6),
                reader.GetString(7),
                reader.GetInt32(8)), cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            var total = summary.SingleOrDefault(r => r.Kind == TotalRow);
            return new OperationsData(
                [.. summary.Where(r => r.Kind == DayRow).Select(r => new DayTrips(r.Day!.Value, r.Trips))],
                total is null
                    ? new PeriodTrips(0, 0, 0, null, null)
                    : new PeriodTrips(total.Shifts, total.Buses, total.Drivers, total.AvgOutbound, total.AvgInbound),
                [.. summary.Where(r => r.Kind == BusRow).Select(r => new BusTrips(
                    r.BusId!.Value, r.InternalNumber!, r.Plate!, r.LineCode!, r.DriverNames!, r.Trips))],
                [.. summary.Where(r => r.Kind == DriverRow).Select(r => new DriverTrips(
                    r.DriverId!.Value, r.DriverName!, r.BusNumbers!, r.Shifts, r.Trips))],
                [.. headwayRows.Where(r => r.Row is not null).Select(r => r.Row!)],
                headwayRows.FirstOrDefault(r => r.Total).Median,
                alerts);
        }, cancellationToken);
    }

    private static SummaryRow ReadSummaryRow(NpgsqlDataReader reader) => new(
        reader.GetInt32(0),
        reader.IsDBNull(1) ? null : reader.GetFieldValue<DateOnly>(1),
        reader.IsDBNull(2) ? null : reader.GetGuid(2),
        reader.IsDBNull(3) ? null : reader.GetGuid(3),
        ReadCounts(reader, 4),
        reader.GetInt32(9),
        reader.GetInt32(10),
        reader.GetInt32(11),
        reader.IsDBNull(12) ? null : reader.GetDouble(12),
        reader.IsDBNull(13) ? null : reader.GetDouble(13),
        reader.IsDBNull(14) ? null : reader.GetString(14),
        reader.IsDBNull(15) ? null : reader.GetString(15),
        reader.IsDBNull(16) ? null : reader.GetString(16),
        reader.IsDBNull(17) ? null : reader.GetFieldValue<string[]>(17),
        reader.IsDBNull(18) ? null : reader.GetString(18),
        reader.IsDBNull(19) ? null : reader.GetFieldValue<string[]>(19));

    private static TripCounts ReadCounts(NpgsqlDataReader reader, int first) => new(
        reader.GetInt32(first),
        reader.GetInt32(first + 1),
        reader.GetInt32(first + 2),
        reader.GetDouble(first + 3),
        reader.GetInt64(first + 4));

    private static async Task<List<T>> ReadListAsync<T>(
        NpgsqlConnection connection,
        string sql,
        OperationsWindow window,
        Func<NpgsqlDataReader, T> read,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        AddParameters(command, window);
        var rows = new List<T>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    internal static void AddParameters(NpgsqlCommand command, OperationsWindow window)
    {
        command.Parameters.AddWithValue("from", window.From.ToUniversalTime());
        command.Parameters.AddWithValue("to", window.To.ToUniversalTime());
        command.Parameters.AddWithValue("now", window.Now.ToUniversalTime());
        command.Parameters.AddWithValue("zone", window.TimeZone);
        command.Parameters.Add(new NpgsqlParameter("line_id", NpgsqlDbType.Uuid) { Value = (object?)window.LineId ?? DBNull.Value });
        if (command.CommandText.Contains("@max_gap", StringComparison.Ordinal))
        {
            command.Parameters.AddWithValue("max_gap", window.MaxHeadway);
        }

        if (command.CommandText.Contains("@band_bounds", StringComparison.Ordinal))
        {
            command.Parameters.Add(new NpgsqlParameter("band_bounds", NpgsqlDbType.Array | NpgsqlDbType.Time)
            {
                Value = BandBounds(window.Bands),
            });
        }
    }

    internal static TimeOnly[] BandBounds(IReadOnlyList<HeadwayBand> bands)
    {
        if (bands.Count == 0 || bands.Zip(bands.Skip(1)).Any(pair => pair.First.ToLocal != pair.Second.FromLocal))
        {
            throw new InvalidOperationException("Las franjas de frecuencia deben ser contiguas.");
        }

        return [.. bands.Select(b => b.FromLocal), bands[^1].ToLocal];
    }

    private sealed record SummaryRow(
        int Kind,
        DateOnly? Day,
        Guid? BusId,
        Guid? DriverId,
        TripCounts Trips,
        int Shifts,
        int Buses,
        int Drivers,
        double? AvgOutbound,
        double? AvgInbound,
        string? InternalNumber,
        string? Plate,
        string? LineCode,
        string[]? DriverNames,
        string? DriverName,
        string[]? BusNumbers);
}
