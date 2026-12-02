using MiBus.Application.Platform.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiBus.Application.Platform;

public static class PlatformServiceCollectionExtensions
{
    public static IServiceCollection AddPlatformAdministration(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<PlatformTenantService>();
        services.AddScoped<TenantUserAccessService>();
        services.AddScoped<DevelopmentSeeder>();
        return services;
    }
}
