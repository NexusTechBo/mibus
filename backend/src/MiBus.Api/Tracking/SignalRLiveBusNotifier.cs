using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Live;
using Microsoft.AspNetCore.SignalR;

namespace MiBus.Api.Tracking;

internal sealed partial class SignalRLiveBusNotifier(
    IHubContext<TrackingHub, ITrackingClient> hubContext,
    LineBroadcastThrottle lineThrottle,
    ILogger<SignalRLiveBusNotifier> logger) : ILiveBusNotifier
{
    public async Task BusMovedAsync(Guid tenantId, BusMoved busMoved)
    {
        ArgumentNullException.ThrowIfNull(busMoved);
        try
        {
            var clients = lineThrottle.ShouldSendToLine(busMoved)
                ? hubContext.Clients.Groups(TrackingGroups.Line(busMoved.LineId, busMoved.Direction), TrackingGroups.Tenant(tenantId))
                : hubContext.Clients.Group(TrackingGroups.Tenant(tenantId));
            await clients.BusMoved(busMoved);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogBroadcastFailed(logger, exception, nameof(ITrackingClient.BusMoved), busMoved.BusId);
        }
    }

    public async Task BusRemovedAsync(Guid tenantId, BusRemoved busRemoved)
    {
        ArgumentNullException.ThrowIfNull(busRemoved);
        lineThrottle.Forget(busRemoved);
        try
        {
            await hubContext.Clients
                .Groups(TrackingGroups.Line(busRemoved.LineId, busRemoved.Direction), TrackingGroups.Tenant(tenantId))
                .BusRemoved(busRemoved);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogBroadcastFailed(logger, exception, nameof(ITrackingClient.BusRemoved), busRemoved.BusId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo difundir {Message} del bus {BusId}.")]
    private static partial void LogBroadcastFailed(ILogger logger, Exception exception, string message, Guid busId);
}
