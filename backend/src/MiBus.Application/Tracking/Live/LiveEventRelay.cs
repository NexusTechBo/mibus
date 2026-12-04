using MiBus.Domain;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Tracking.Live;

public enum ShiftAutoCloseReason
{
    Inactivity,

    DailyCutoff,
}

public sealed record ShiftClosedRelay(
    Guid EventId,
    Guid TenantId,
    Guid ShiftId,
    Guid DriverId,
    Guid BusId,
    Guid LineId,
    Direction? Direction,
    ShiftAutoCloseReason Reason);

public interface ILiveEventRelay
{
    Task<bool> PublishShiftClosedAsync(ShiftClosedRelay message, CancellationToken cancellationToken);

    Task<bool> TryClaimAsync(Guid eventId, CancellationToken cancellationToken);
}

public interface IShiftClosurePublisher
{
    Task ShiftAutoClosedAsync(Shift shift, ShiftAutoCloseReason reason);
}

public sealed class RelayShiftClosurePublisher(ILiveBusStore store, ILiveEventRelay relay) : IShiftClosurePublisher
{
    public async Task ShiftAutoClosedAsync(Shift shift, ShiftAutoCloseReason reason)
    {
        ArgumentNullException.ThrowIfNull(shift);
        var removal = await store.RemoveAsync(shift.TenantId, shift.BusId, shift.Id, shift.LineId, CancellationToken.None);
        await relay.PublishShiftClosedAsync(
            new ShiftClosedRelay(
                Guid.CreateVersion7(),
                shift.TenantId,
                shift.Id,
                shift.DriverId,
                shift.BusId,
                shift.LineId,
                removal?.Direction,
                reason),
            CancellationToken.None);
    }
}
