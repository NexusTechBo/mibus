using MiBus.Application.Shifts;

namespace MiBus.Worker.Jobs;

public sealed partial class TripDistanceJob(
    TenantJobRunner runner,
    TripDistanceOptions options,
    TimeProvider timeProvider,
    ILogger<TripDistanceJob> logger) : ScheduledJob(timeProvider, logger)
{
    protected override string Name => "trip-distance";

    public override Task RunOnceAsync(CancellationToken cancellationToken) =>
        runner.RunForEachTenantAsync(
            Name,
            async (services, ct) =>
            {
                var summary = await services.GetRequiredService<TripDistanceService>().RunAsync(ct);
                if (summary.Skipped)
                {
                    LogSkipped(logger);
                }
                else if (summary.Measured > 0)
                {
                    LogMeasured(logger, summary.Measured);
                }
            },
            cancellationToken);

    protected override DateTimeOffset NextRun(DateTimeOffset now) => now + options.Interval;

    [LoggerMessage(Level = LogLevel.Information, Message = "Distancia calculada para {Measured} vueltas.")]
    private static partial void LogMeasured(ILogger logger, int measured);

    [LoggerMessage(Level = LogLevel.Information, Message = "Distancia de vueltas pospuesta: el historial de posiciones está atrasado o Redis no responde.")]
    private static partial void LogSkipped(ILogger logger);
}
