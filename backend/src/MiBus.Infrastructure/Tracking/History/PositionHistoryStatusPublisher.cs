using MiBus.Application.Tracking.Live;
using Microsoft.Extensions.Hosting;

namespace MiBus.Infrastructure.Tracking.History;

public sealed class PositionHistoryStatusPublisher(
    PositionHistoryWriter writer,
    ILiveSignals signals,
    TimeProvider timeProvider) : BackgroundService
{
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan SignalTtl = TimeSpan.FromSeconds(30);

    public static bool IsBehind(PositionHistoryWriter writer, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(writer);
        return writer.FailingSince is not null || writer.IsDegraded(now);
    }

    public async Task PublishOnceAsync(CancellationToken cancellationToken)
    {
        if (IsBehind(writer, timeProvider.GetUtcNow()))
        {
            await signals.ReportHistoryBehindAsync(SignalTtl, cancellationToken);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await PublishOnceAsync(stoppingToken);
                await Task.Delay(Period, timeProvider, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
