using MiBus.Application.Platform.Maintenance;
using MiBus.Application.Tenancy;

namespace MiBus.Worker.Jobs;

public sealed partial class TenantJobRunner(IServiceScopeFactory scopes, ILogger<TenantJobRunner> logger)
{
    public async Task<int> RunForEachTenantAsync(
        string job,
        Func<IServiceProvider, CancellationToken, Task> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        IReadOnlyList<Guid> tenants;
        await using (var scope = scopes.CreateAsyncScope())
        {
            tenants = await scope.ServiceProvider.GetRequiredService<PlatformMaintenanceService>().ActiveTenantIdsAsync(cancellationToken);
        }

        var failures = 0;
        foreach (var tenantId in tenants)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                using var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextOverride>().Override(tenantId);
                await work(scope.ServiceProvider, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                failures++;
                LogTenantFailed(logger, exception, job, tenantId);
            }
        }

        return failures;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "La tarea {Job} falló en la central {TenantId}; se sigue con las demás.")]
    private static partial void LogTenantFailed(ILogger logger, Exception exception, string job, Guid tenantId);
}
