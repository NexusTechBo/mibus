using MiBus.Application.Platform.Maintenance;

namespace MiBus.Worker.Jobs;

public sealed partial class RefreshTokenPurgeJob(
    IServiceScopeFactory scopes,
    RefreshTokenJobOptions options,
    TimeProvider timeProvider,
    ILogger<RefreshTokenPurgeJob> logger) : ScheduledJob(timeProvider, logger)
{
    protected override string Name => "refresh-token-purge";

    public override async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var deleted = await scope.ServiceProvider.GetRequiredService<PlatformMaintenanceService>()
            .PurgeExpiredRefreshTokensAsync(options.BatchSize, cancellationToken);
        LogPurged(logger, deleted);
    }

    protected override DateTimeOffset NextRun(DateTimeOffset now) => Daily(now, options.RunAtLocal);

    [LoggerMessage(Level = LogLevel.Information, Message = "Se borraron {Deleted} refresh tokens vencidos.")]
    private static partial void LogPurged(ILogger logger, int deleted);
}
