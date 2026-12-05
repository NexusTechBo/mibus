using MiBus.Application.Persistence;
using MiBus.Domain;
using MiBus.Domain.Routes;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Shifts;

internal static class ShiftQueries
{
    public static IQueryable<DriverShiftResponse> DriverShifts(IAppDbContext db, IQueryable<Shift> shifts) =>
        from shift in shifts
        join bus in db.Buses on shift.BusId equals bus.Id
        join line in db.Lines on shift.LineId equals line.Id
        select new DriverShiftResponse(
            shift.Id,
            shift.Status,
            new ShiftBusResponse(bus.Id, bus.InternalNumber, bus.Plate),
            new ShiftLineResponse(line.Id, line.Code, line.Name),
            shift.StartedAt,
            shift.EndedAt,
            shift.Trips
                .Where(trip => trip.EndedAt == null)
                .Select(trip => new CurrentTripResponse(trip.Id, trip.Sequence, trip.Direction, trip.RouteId, trip.StartedAt))
                .FirstOrDefault(),
            shift.Trips.Count(),
            db.OccupancyReports
                .Where(report => report.ShiftId == shift.Id)
                .OrderByDescending(report => report.ReportedAt)
                .Select(report => new ShiftOccupancyResponse(report.Level, report.ReportedAt))
                .FirstOrDefault(),
            Array.Empty<RouteEndResponse>());

    public static IQueryable<ShiftSummaryResponse> Summaries(IAppDbContext db, IQueryable<Shift> shifts) =>
        from shift in shifts
        join bus in db.Buses on shift.BusId equals bus.Id
        join line in db.Lines on shift.LineId equals line.Id
        join driver in db.Drivers on shift.DriverId equals driver.Id
        orderby shift.StartedAt descending, shift.Id descending
        select new ShiftSummaryResponse(
            shift.Id,
            shift.Status,
            new ShiftBusResponse(bus.Id, bus.InternalNumber, bus.Plate),
            new ShiftLineResponse(line.Id, line.Code, line.Name),
            new ShiftDriverResponse(driver.Id, driver.FullName),
            shift.StartedAt,
            shift.EndedAt,
            shift.Trips.Where(trip => trip.EndedAt == null).Select(trip => (Direction?)trip.Direction).FirstOrDefault(),
            shift.Trips.Count());

    public static async Task<ShiftDetailResponse?> DetailAsync(IAppDbContext db, Guid id, CancellationToken cancellationToken)
    {
        var shift = await (
                from s in db.Shifts.AsNoTracking()
                join bus in db.Buses on s.BusId equals bus.Id
                join line in db.Lines on s.LineId equals line.Id
                join driver in db.Drivers on s.DriverId equals driver.Id
                where s.Id == id
                select new
                {
                    s.Id,
                    s.Status,
                    Bus = new ShiftBusResponse(bus.Id, bus.InternalNumber, bus.Plate),
                    Line = new ShiftLineResponse(line.Id, line.Code, line.Name),
                    Driver = new ShiftDriverResponse(driver.Id, driver.FullName),
                    s.StartedAt,
                    s.EndedAt,
                    s.StartedByUserId,
                    s.ClosedByUserId,
                    s.CloseNote,
                })
            .SingleOrDefaultAsync(cancellationToken);
        if (shift is null)
        {
            return null;
        }

        var trips = await db.Trips.AsNoTracking()
            .Where(trip => trip.ShiftId == id)
            .OrderBy(trip => trip.Sequence)
            .Select(trip => new ShiftTripResponse(
                trip.Id, trip.Sequence, trip.Direction, trip.RouteId, trip.StartedAt, trip.EndedAt, trip.DistanceM))
            .ToListAsync(cancellationToken);

        return new ShiftDetailResponse(
            shift.Id,
            shift.Status,
            shift.Bus,
            shift.Line,
            shift.Driver,
            shift.StartedAt,
            shift.EndedAt,
            shift.StartedByUserId,
            shift.ClosedByUserId,
            shift.CloseNote,
            trips);
    }

    public static Task<Guid?> ActiveShiftOfDriverAsync(IAppDbContext db, Guid driverId, CancellationToken cancellationToken) =>
        db.Shifts.AsNoTracking()
            .Where(s => s.DriverId == driverId && s.Status == ShiftStatus.Active)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public static async Task<ShiftRuleException?> BusInShiftAsync(
        IAppDbContext db,
        Guid busId,
        string internalNumber,
        CancellationToken cancellationToken)
    {
        var active = await (
                from shift in db.Shifts.AsNoTracking()
                join driver in db.Drivers on shift.DriverId equals driver.Id
                where shift.BusId == busId && shift.Status == ShiftStatus.Active
                select new { shift.Id, driver.FullName })
            .FirstOrDefaultAsync(cancellationToken);
        return active is null ? null : ShiftRuleException.BusInShift(active.Id, internalNumber, active.FullName);
    }

    public static Task<ShiftStatus?> StatusAsync(IAppDbContext db, Guid shiftId, CancellationToken cancellationToken) =>
        db.Shifts.AsNoTracking()
            .Where(s => s.Id == shiftId)
            .Select(s => (ShiftStatus?)s.Status)
            .FirstOrDefaultAsync(cancellationToken);

    public static Task<Guid?> PublishedRouteAsync(IAppDbContext db, Guid lineId, Direction direction, CancellationToken cancellationToken) =>
        db.Routes.AsNoTracking()
            .Where(r => r.LineId == lineId && r.Direction == direction && r.Status == RouteStatus.Published)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(cancellationToken);
}
