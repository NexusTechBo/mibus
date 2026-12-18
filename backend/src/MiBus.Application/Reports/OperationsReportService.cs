using System.Globalization;
using FluentValidation;
using MiBus.Application.Alerts;
using MiBus.Application.Common;
using MiBus.Application.Persistence;
using MiBus.Domain.Alerts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Reports;

public sealed class OperationsReportService(
    IAppDbContext db,
    IOperationsReportQueries queries,
    IXlsxReportWriter xlsx,
    IValidator<OperationsReportQuery> validator,
    TimeProvider timeProvider)
{
    public async Task<OperationsReportResponse?> GetAsync(OperationsReportQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        string? lineCode = null;
        if (query.LineId is { } lineId)
        {
            lineCode = await db.Lines.AsNoTracking().Where(l => l.Id == lineId).Select(l => l.Code).FirstOrDefaultAsync(cancellationToken);
            if (lineCode is null)
            {
                return null;
            }
        }

        var now = timeProvider.GetUtcNow();
        var data = await queries.ReadAsync(
            new OperationsWindow(
                BoliviaTime.StartOfDay(query.From),
                BoliviaTime.StartOfDay(query.To.AddDays(1)),
                query.LineId,
                now,
                BoliviaTime.ZoneId,
                HeadwayBands.All,
                HeadwayBands.MaxHeadway),
            cancellationToken);
        return Assemble(query, lineCode, now, data);
    }

    public async Task<ReportFile?> ExportAsync(OperationsReportQuery query, CancellationToken cancellationToken)
    {
        var report = await GetAsync(query, cancellationToken);
        return report is null ? null : new ReportFile(xlsx.Write(report), FileName(report));
    }

    public static string FileName(OperationsReportResponse report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var line = report.LineCode is { } code ? SafeName(code) : "todas";
        return string.Create(CultureInfo.InvariantCulture, $"operacion_{line}_{report.From:yyyy-MM-dd}_{report.To:yyyy-MM-dd}.xlsx");
    }

    internal static OperationsReportResponse Assemble(OperationsReportQuery query, string? lineCode, DateTimeOffset now, OperationsData data)
    {
        var tripsByDay = data.Days.ToDictionary(day => day.Date, day => day.Trips);
        var alertsByDay = data.Alerts.GroupBy(a => a.Date).ToDictionary(g => g.Key, g => g.Sum(a => a.Count));
        var alertsByBus = data.Alerts.GroupBy(a => a.BusId).ToDictionary(g => g.Key, g => g.Sum(a => a.Count));
        var alertsByDriver = data.Alerts.GroupBy(a => a.DriverId).ToDictionary(g => g.Key, g => g.Sum(a => a.Count));
        var days = new List<OperationsDayResponse>();
        for (var date = query.From; date <= query.To; date = date.AddDays(1))
        {
            var trips = tripsByDay.GetValueOrDefault(date) ?? NoTrips;
            days.Add(new OperationsDayResponse(
                date,
                trips.Completed,
                trips.Incomplete,
                Minutes(trips.Minutes),
                Kilometers(trips.DistanceM),
                alertsByDay.GetValueOrDefault(date)));
        }

        int AlertsOf(AlertType type) => data.Alerts.Where(a => a.Type == type).Sum(a => a.Count);
        var totals = new OperationsTotalsResponse(
            data.Days.Sum(d => d.Trips.Completed),
            data.Days.Sum(d => d.Trips.Incomplete),
            data.Days.Sum(d => d.Trips.Unmeasured),
            Minutes(data.Days.Sum(d => d.Trips.Minutes)),
            Kilometers(data.Days.Sum(d => d.Trips.DistanceM)),
            data.Period.Shifts,
            data.Period.Buses,
            data.Period.Drivers,
            new TripMinutesByDirection(Round(data.Period.AvgOutboundMinutes), Round(data.Period.AvgInboundMinutes)),
            Round(data.MedianHeadwayMinutes),
            new AlertTypeCounts(AlertsOf(AlertType.OffRoute), AlertsOf(AlertType.Stopped), AlertsOf(AlertType.NoSignal)));

        var headways = data.Headways
            .Where(h => h.BandIndex >= 1 && h.BandIndex <= HeadwayBands.All.Count)
            .OrderBy(h => h.LineCode, StringComparer.Ordinal)
            .ThenBy(h => h.Direction)
            .ThenBy(h => h.BandIndex)
            .Select(h => new HeadwayResponse(
                h.LineId,
                h.LineCode,
                h.Direction,
                HeadwayBands.All[h.BandIndex - 1].ToResponse(),
                Math.Round(h.MedianMinutes, 1, MidpointRounding.AwayFromZero),
                h.Samples))
            .ToList();

        var busesWithTrips = data.Buses.Select(b => b.BusId).ToHashSet();
        var alertOnlyBuses = data.Alerts
            .Where(a => !busesWithTrips.Contains(a.BusId))
            .GroupBy(a => a.BusId)
            .Select(g => g.First())
            .Select(a => new BusTrips(a.BusId, a.InternalNumber, a.Plate, a.LineCode, [], NoTrips));
        var driversWithTrips = data.Drivers.Select(d => d.DriverId).ToHashSet();
        var alertOnlyDrivers = data.Alerts
            .Where(a => !driversWithTrips.Contains(a.DriverId))
            .GroupBy(a => a.DriverId)
            .Select(g => g.First())
            .Select(a => new DriverTrips(a.DriverId, a.DriverName, [], 0, NoTrips));

        var buses = data.Buses
            .Concat(alertOnlyBuses)
            .OrderBy(b => b.LineCode, StringComparer.Ordinal)
            .ThenBy(b => b.InternalNumber.Length)
            .ThenBy(b => b.InternalNumber, StringComparer.Ordinal)
            .Select(b => new BusOperationsResponse(
                b.BusId,
                b.InternalNumber,
                b.Plate,
                b.LineCode,
                b.Drivers,
                b.Trips.Completed,
                b.Trips.Incomplete,
                Minutes(b.Trips.Minutes),
                Kilometers(b.Trips.DistanceM),
                alertsByBus.GetValueOrDefault(b.BusId)))
            .ToList();

        var drivers = data.Drivers
            .Concat(alertOnlyDrivers)
            .OrderBy(d => d.FullName, NameOrder)
            .ThenBy(d => d.DriverId)
            .Select(d => new DriverOperationsResponse(
                d.DriverId,
                d.FullName,
                d.Buses,
                d.Shifts,
                d.Trips.Completed,
                d.Trips.Incomplete,
                Minutes(d.Trips.Minutes),
                Kilometers(d.Trips.DistanceM),
                alertsByDriver.GetValueOrDefault(d.DriverId)))
            .ToList();

        return new OperationsReportResponse(query.From, query.To, query.LineId, lineCode, now, totals, days, headways, buses, drivers);
    }

    private static readonly TripCounts NoTrips = new(0, 0, 0, 0, 0);

    private static readonly StringComparer NameOrder = CreateNameOrder();

    private static StringComparer CreateNameOrder()
    {
        try
        {
            return StringComparer.Create(CultureInfo.GetCultureInfo("es-BO"), CompareOptions.IgnoreCase);
        }
        catch (CultureNotFoundException)
        {
            return StringComparer.OrdinalIgnoreCase;
        }
    }

    private static int Minutes(double minutes) => (int)Math.Round(minutes, MidpointRounding.AwayFromZero);

    private static double Kilometers(long meters) => Math.Round(meters / 1000.0, 1, MidpointRounding.AwayFromZero);

    private static double? Round(double? value) => value is { } v ? Math.Round(v, 1, MidpointRounding.AwayFromZero) : null;

    private static string SafeName(string code)
    {
        var safe = new string([.. code.Where(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')]);
        return safe.Length == 0 ? "linea" : safe;
    }
}
