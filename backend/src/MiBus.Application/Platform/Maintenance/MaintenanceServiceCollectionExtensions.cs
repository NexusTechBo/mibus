using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiBus.Application.Platform.Maintenance;

public static class MaintenanceServiceCollectionExtensions
{
    public static IServiceCollection AddPlatformMaintenance(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<PlatformMaintenanceService>();
        return services;
    }
}
