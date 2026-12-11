using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using Microsoft.Extensions.Logging;

namespace MiBus.Application.Tracking.Live;

public interface IShiftLiveEvents
{
    Task ShiftOpenedAsync(Guid driverId);

    Task TripStartedAsync(Shift shift, Direction previousDirection);

    Task ShiftClosedAsync(Shift shift);

    Task OccupancyReportedAsync(Shift shift, OccupancyLevel level, DateTimeOffset reportedAt);

    Task ShiftClosedElsewhereAsync(ShiftClosedRelay message);
}

public sealed partial class ShiftLiveEvents(
    IActiveShiftCache cache,
    ILiveBusStore store,
    ILiveBusNotifier notifier,
    ILiveEventRelay relay,
    IShiftStatusReader shiftStatus,
    TimeProvider timeProvider,
    LiveBusOptions options,
    EtaOptions etaOptions,
    ILogger<ShiftLiveEvents> logger) : IShiftLiveEvents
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
                LiveBusMessages.ToBusMoved(state, timeProvider.GetUtcNow(), options.OccupancyStaleAfter, etaOptions.MaxOffRouteM));
        }
    }

    public async Task ShiftClosedElsewhereAsync(ShiftClosedRelay message)
    {
        ArgumentNullException.ThrowIfNull(message);
        cache.Invalidate(message.DriverId);
        if (message.Direction is not { } direction || await IsStillActiveAsync(message))
        {
            return;
        }

        if (await relay.TryClaimAsync(message.EventId, CancellationToken.None))
        {
            await notifier.BusRemovedAsync(
                message.TenantId,
                new BusRemoved(message.BusId, message.LineId, direction, BusRemovedReason.ShiftEnded));
        }
    }

    private async Task<bool> IsStillActiveAsync(ShiftClosedRelay message)
    {
        try
        {
            return await shiftStatus.IsActiveAsync(message.TenantId, message.ShiftId, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogStatusUnavailable(logger, exception, message.ShiftId);
            return true;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo comprobar en la base el cierre del turno {ShiftId}; no se difunde BusRemoved.")]
    private static partial void LogStatusUnavailable(ILogger logger, Exception exception, Guid shiftId);
}
