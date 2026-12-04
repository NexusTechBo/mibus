using MiBus.Application.Platform.Maintenance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiBus.Infrastructure.Persistence;

public static class MaintenanceServiceCollectionExtensions
{
    public static IServiceCollection AddPositionPartitionMaintenance(this IServiceCollection services)
    {
        services.TryAddSingleton<IPositionPartitionMaintenance>(provider => new PositionPartitionMaintenance(provider));
        return services;
    }
}
