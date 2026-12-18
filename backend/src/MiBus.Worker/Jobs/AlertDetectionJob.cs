using System.Diagnostics;
using MiBus.Application.Alerts;

namespace MiBus.Worker.Jobs;

public sealed partial class AlertDetectionJob(
    TenantJobRunner runner,
    AlertDetectionOptions options,
    TimeProvider timeProvider,
    ILogger<AlertDetectionJob> logger) : ScheduledJob(timeProvider, logger)
{
    protected override string Name => "alert-detection";

    public override async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var opened = 0;
        var closed = 0;
        await runner.RunForEachTenantAsync(
            Name,
            async (services, ct) =>
            {
                var summary = await services.GetRequiredService<AlertDetector>().RunAsync(ct);
                opened += summary.Opened;
                closed += summary.Closed;
            },
            cancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        AlertMetrics.PassDuration.Record(elapsed);
        if (opened + closed > 0)
        {
            LogPass(logger, opened, closed, elapsed);
        }
    }

    protected override DateTimeOffset NextRun(DateTimeOffset now) => now + options.Interval;

    [LoggerMessage(Level = LogLevel.Information, Message = "Alertas: {Opened} abiertas y {Closed} cerradas en {ElapsedMs:0} ms.")]
    private static partial void LogPass(ILogger logger, int opened, int closed, double elapsedMs);
}
