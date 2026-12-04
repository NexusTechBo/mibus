using MiBus.Application.Shifts;

namespace MiBus.Worker.Jobs;

public sealed partial class ShiftAutoCloseJob(
    TenantJobRunner runner,
    ShiftAutoCloseOptions options,
    TimeProvider timeProvider,
    ILogger<ShiftAutoCloseJob> logger) : ScheduledJob(timeProvider, logger)
{
    protected override string Name => "shift-auto-close";

    public override Task RunOnceAsync(CancellationToken cancellationToken) =>
        runner.RunForEachTenantAsync(
            Name,
            async (services, ct) =>
            {
                var summary = await services.GetRequiredService<ShiftAutoCloser>().RunAsync(ct);
                if (summary.Inactivity + summary.DailyCutoff > 0)
                {
                    LogClosed(logger, summary.Inactivity, summary.DailyCutoff);
                }
            },
            cancellationToken);

    protected override DateTimeOffset NextRun(DateTimeOffset now) => now + options.Interval;

    [LoggerMessage(Level = LogLevel.Information, Message = "Turnos cerrados automáticamente: {Inactivity} por inactividad y {DailyCutoff} por el corte diario.")]
    private static partial void LogClosed(ILogger logger, int inactivity, int dailyCutoff);
}
