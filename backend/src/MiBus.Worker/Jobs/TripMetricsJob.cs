using MiBus.Application.Shifts;

namespace MiBus.Worker.Jobs;

public sealed partial class TripMetricsJob(
    TenantJobRunner runner,
    TripMetricsOptions options,
    TimeProvider timeProvider,
    ILogger<TripMetricsJob> logger) : ScheduledJob(timeProvider, logger)
{
    protected override string Name => "trip-metrics";

    public override Task RunOnceAsync(CancellationToken cancellationToken) =>
        runner.RunForEachTenantAsync(
            Name,
            async (services, ct) =>
            {
                var summary = await services.GetRequiredService<TripMetricsService>().RunAsync(ct);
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

    [LoggerMessage(Level = LogLevel.Information, Message = "Métricas calculadas para {Measured} vueltas (distancia, avance cubierto y paso por el punto medio).")]
    private static partial void LogMeasured(ILogger logger, int measured);

    [LoggerMessage(Level = LogLevel.Information, Message = "Métricas de vueltas pospuestas: el historial de posiciones está atrasado o Redis no responde.")]
    private static partial void LogSkipped(ILogger logger);
}
