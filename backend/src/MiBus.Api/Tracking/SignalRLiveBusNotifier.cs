using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Live;
using Microsoft.AspNetCore.SignalR;

namespace MiBus.Api.Tracking;

internal sealed partial class SignalRLiveBusNotifier(
    IHubContext<TrackingHub, ITrackingClient> hubContext,
    LineBroadcastThrottle lineThrottle,
    ILogger<SignalRLiveBusNotifier> logger) : ILiveBusNotifier
{
    public Task BusMovedAsync(Guid tenantId, BusMoved busMoved)
    {
        ArgumentNullException.ThrowIfNull(busMoved);
        var toTenant = BroadcastAsync(
            nameof(ITrackingClient.BusMoved),
            busMoved.BusId,
            () => hubContext.Clients
                .Groups(TrackingGroups.Tenant(tenantId), TrackingGroups.TenantLine(tenantId, busMoved.LineId))
                .BusMoved(busMoved));
        if (!lineThrottle.ShouldSendToLine(busMoved))
        {
            return toTenant;
        }

        var toLine = BroadcastAsync(
            nameof(ITrackingClient.LineBusMoved),
            busMoved.BusId,
            () => hubContext.Clients.Group(TrackingGroups.Line(busMoved.LineId, busMoved.Direction))
                .LineBusMoved(LiveBusMessages.ToLineBusMoved(busMoved)));
        return Task.WhenAll(toLine, toTenant);
    }

    public Task BusRemovedAsync(Guid tenantId, BusRemoved busRemoved)
    {
        ArgumentNullException.ThrowIfNull(busRemoved);
        lineThrottle.Forget(busRemoved);
        return BroadcastAsync(
            nameof(ITrackingClient.BusRemoved),
            busRemoved.BusId,
            () => hubContext.Clients
                .Groups(
                    TrackingGroups.Line(busRemoved.LineId, busRemoved.Direction),
                    TrackingGroups.Tenant(tenantId),
                    TrackingGroups.TenantLine(tenantId, busRemoved.LineId))
                .BusRemoved(busRemoved));
    }

    private async Task BroadcastAsync(string message, Guid busId, Func<Task> send)
    {
        try
        {
            await send();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogBroadcastFailed(logger, exception, message, busId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo difundir {Message} del bus {BusId}.")]
    private static partial void LogBroadcastFailed(ILogger logger, Exception exception, string message, Guid busId);
}
