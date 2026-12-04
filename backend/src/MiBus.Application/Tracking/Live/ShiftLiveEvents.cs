using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Domain;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Tracking.Live;

public interface IShiftLiveEvents
{
    Task ShiftOpenedAsync(Guid driverId);

    Task TripStartedAsync(Shift shift, Direction previousDirection);

    Task ShiftClosedAsync(Shift shift);

    Task OccupancyReportedAsync(Shift shift, OccupancyLevel level, DateTimeOffset reportedAt);
}

public sealed class ShiftLiveEvents(
    IActiveShiftCache cache,
    ILiveBusStore store,
    ILiveBusNotifier notifier,
    TimeProvider timeProvider,
    LiveBusOptions options) : IShiftLiveEvents
{
    public Task ShiftOpenedAsync(Guid driverId)
    {
        cache.Invalidate(driverId);
        return Task.CompletedTask;
    }

    public async Task TripStartedAsync(Shift shift, Direction previousDirection)
    {
        ArgumentNullException.ThrowIfNull(shift);
        cache.Invalidate(shift.DriverId);
        if (shift.CurrentTrip is not { } trip || trip.Direction == previousDirection)
        {
            return;
        }

        var started = await store.StartTripAsync(
            new LiveTripStart(shift.BusId, shift.Id, shift.LineId, previousDirection, trip.Id, trip.Sequence, trip.Direction, trip.RouteId),
            CancellationToken.None);
        if (started)
        {
            await notifier.BusRemovedAsync(
                shift.TenantId,
                new BusRemoved(shift.BusId, shift.LineId, previousDirection, BusRemovedReason.DirectionChanged));
        }
    }

    public async Task ShiftClosedAsync(Shift shift)
    {
        ArgumentNullException.ThrowIfNull(shift);
        cache.Invalidate(shift.DriverId);
        var removal = await store.RemoveAsync(shift.TenantId, shift.BusId, shift.Id, shift.LineId, CancellationToken.None);
        if (removal is not null)
        {
            await notifier.BusRemovedAsync(
                shift.TenantId,
                new BusRemoved(removal.BusId, removal.LineId, removal.Direction, BusRemovedReason.ShiftEnded));
        }
    }

    public async Task OccupancyReportedAsync(Shift shift, OccupancyLevel level, DateTimeOffset reportedAt)
    {
        ArgumentNullException.ThrowIfNull(shift);
        var state = await store.SetOccupancyAsync(new LiveOccupancy(shift.BusId, shift.Id, level, reportedAt), CancellationToken.None);
        if (state is not null && state.ShiftId == shift.Id)
        {
            await notifier.BusMovedAsync(
                shift.TenantId,
                LiveBusMessages.ToBusMoved(state, timeProvider.GetUtcNow(), options.OccupancyStaleAfter));
        }
    }
}
