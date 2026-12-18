using MiBus.Application.Common;
using MiBus.Application.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Reports;

public sealed class TodayReportService(IAppDbContext db, TimeProvider timeProvider)
{
    public async Task<TodayReportResponse?> GetAsync(Guid? lineId, CancellationToken cancellationToken)
    {
        if (lineId == Guid.Empty)
        {
            throw RequestErrors.Invalid("lineId", "La línea no es válida.");
        }

        var today = BoliviaTime.Today(timeProvider);
        var start = BoliviaTime.StartOfDay(today);
        var end = BoliviaTime.StartOfDay(today.AddDays(1));
        var shifts = db.Shifts.AsQueryable();
        if (lineId is { } line)
        {
            if (!await db.Lines.AsNoTracking().AnyAsync(l => l.Id == line, cancellationToken))
            {
                return null;
            }

            shifts = shifts.Where(s => s.LineId == line);
        }

        var byBus = await (
                from trip in db.Trips
                where trip.StartedAt >= start && trip.StartedAt < end
                join shift in shifts on trip.ShiftId equals shift.Id
                group trip by shift.BusId into bus
                select new BusTripsTodayResponse(
                    bus.Key,
                    bus.Count(t => t.MeasuredAt != null && t.Completed == true),
                    bus.Count(t => t.MeasuredAt != null && t.Completed == false),
                    bus.Count(t => t.MeasuredAt == null)))
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        byBus.Sort((left, right) => left.BusId.CompareTo(right.BusId));
        return new TodayReportResponse(
            today,
            byBus.Sum(b => b.CompletedTrips),
            byBus.Sum(b => b.IncompleteTrips),
            byBus.Sum(b => b.PendingTrips),
            byBus);
    }
}
