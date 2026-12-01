using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

public interface IBusPositionNotifier
{
    Task NotifyBusMovedAsync(BusMoved busMoved, CancellationToken cancellationToken);
}
