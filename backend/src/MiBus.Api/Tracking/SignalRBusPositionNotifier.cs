using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using Microsoft.AspNetCore.SignalR;

namespace MiBus.Api.Tracking;

/// <summary>Difunde <c>BusMoved</c> al grupo de SignalR de la línea y sentido del bus.</summary>
internal sealed class SignalRBusPositionNotifier(IHubContext<TrackingHub, ITrackingClient> hubContext)
    : IBusPositionNotifier
{
    public Task NotifyBusMovedAsync(BusMoved busMoved, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(busMoved);
        return hubContext.Clients.Group(TrackingGroups.Line(busMoved.LineId, busMoved.Direction)).BusMoved(busMoved);
    }
}
