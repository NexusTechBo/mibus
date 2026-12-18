using MiBus.Application.Common;
using MiBus.Application.Persistence;
using MiBus.Application.Shifts;
using MiBus.Domain.Alerts;

namespace MiBus.Application.Alerts;

public sealed record AlertRow(
    Alert Alert,
    string LineCode,
    string InternalNumber,
    string Plate,
    string DriverName,
    string? AcknowledgedByName)
{
    public AlertResponse ToResponse() => new(
        Alert.Id,
        Alert.Type,
        Alert.Status,
        Alert.LineId,
        LineCode,
        Alert.BusId,
        InternalNumber,
        Plate,
        Alert.ShiftId,
        Alert.TripId,
        Alert.Direction,
        new ShiftDriverResponse(Alert.DriverId, DriverName),
        Alert.StartedAt,
        Alert.OpenedAt,
        Alert.ClosedAt,
        Alert.CloseReason,
        Alert.PeakOffRouteM,
        Alert.LandmarkName,
        Alert.Location?.Y,
        Alert.Location?.X,
        Alert.AcknowledgedAt,
        Alert.AcknowledgedAt is null ? null : AcknowledgedByName,
        Alert.Note);
}

public static class AlertQueries
{
    public static IQueryable<Alert> Filter(IAppDbContext db, AlertListQuery query)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(query);
        var alerts = db.Alerts.AsQueryable();
        if (query.Status == AlertStatus.Open)
        {
            alerts = alerts.Where(a => a.ClosedAt == null);
        }
        else if (query.Status == AlertStatus.Closed)
        {
            alerts = alerts.Where(a => a.ClosedAt != null);
        }

        if (query.Type is { } type)
        {
            alerts = alerts.Where(a => a.Type == type);
        }

        if (query.LineId is { } lineId)
        {
            alerts = alerts.Where(a => a.LineId == lineId);
        }

        if (query.BusId is { } busId)
        {
            alerts = alerts.Where(a => a.BusId == busId);
        }

        if (query.Acknowledged is { } acknowledged)
        {
            alerts = acknowledged ? alerts.Where(a => a.AcknowledgedAt != null) : alerts.Where(a => a.AcknowledgedAt == null);
        }

        if (query.From is { } from)
        {
            var fromUtc = from.ToUniversalTime();
            alerts = alerts.Where(a => a.OpenedAt >= fromUtc);
        }

        if (query.To is { } to)
        {
            var toUtc = to.ToUniversalTime();
            alerts = alerts.Where(a => a.OpenedAt < toUtc);
        }

        if (RequestErrors.SearchTerm(query.Q) is { } term)
        {
            var code = RequestErrors.CompactCode(term);
            alerts = alerts.Where(a =>
                db.Buses.Any(b => b.Id == a.BusId && (b.InternalNumber.ToLower().Contains(code) || b.Plate.ToLower().Contains(code)))
                || db.Drivers.Any(d => d.Id == a.DriverId && d.FullName.ToLower().Contains(term)));
        }

        return alerts;
    }

    public static IQueryable<AlertRow> Rows(IAppDbContext db, IQueryable<Alert> alerts)
    {
        ArgumentNullException.ThrowIfNull(db);
        return from alert in alerts
               join line in db.Lines on alert.LineId equals line.Id
               join bus in db.Buses on alert.BusId equals bus.Id
               join driver in db.Drivers on alert.DriverId equals driver.Id
               orderby alert.OpenedAt descending, alert.Id descending
               select new AlertRow(
                   alert,
                   line.Code,
                   bus.InternalNumber,
                   bus.Plate,
                   driver.FullName,
                   db.Users.Where(u => u.Id == alert.AcknowledgedByUserId).Select(u => u.FullName).FirstOrDefault());
    }

    public static IQueryable<AlertRow> List(IAppDbContext db, AlertListQuery query) =>
        Rows(db, Filter(db, query));
}
