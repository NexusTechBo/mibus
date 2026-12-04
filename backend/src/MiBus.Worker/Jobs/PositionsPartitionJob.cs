using MiBus.Application.Platform.Maintenance;

namespace MiBus.Worker.Jobs;

public sealed partial class PositionsPartitionJob(
    IServiceScopeFactory scopes,
    PartitionJobOptions options,
    TimeProvider timeProvider,
    ILogger<PositionsPartitionJob> logger) : ScheduledJob(timeProvider, logger)
{
    protected override string Name => "positions-partitions";

    public override async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var changes = await scope.ServiceProvider.GetRequiredService<PlatformMaintenanceService>()
            .MaintainPositionPartitionsAsync(options.MonthsAhead, options.RetentionDays, cancellationToken);
        foreach (var change in changes)
        {
            LogChange(logger, change.Action, change.PartitionName);
        }
    }

    protected override DateTimeOffset NextRun(DateTimeOffset now) => Daily(now, options.RunAtLocal);

    [LoggerMessage(Level = LogLevel.Information, Message = "Partición del historial {Action}: {Partition}.")]
    private static partial void LogChange(ILogger logger, string action, string partition);
}
