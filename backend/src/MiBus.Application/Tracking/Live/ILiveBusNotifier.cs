using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking.Live;

public interface ILiveBusNotifier
{
    Task BusMovedAsync(Guid tenantId, BusMoved busMoved);

    Task BusRemovedAsync(Guid tenantId, BusRemoved busRemoved);
}
