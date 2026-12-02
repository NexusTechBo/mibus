using MiBus.Application.Platform.Bootstrap;
using MiBus.Infrastructure.Persistence.Interceptors;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace MiBus.Infrastructure.Persistence;

public static class PlatformBootstrapServiceCollectionExtensions
{
    public const string ConnectionName = "Migrator";

    public static IServiceCollection AddPlatformBootstrapPersistence(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<TimestampsInterceptor>();
        services.AddKeyedSingleton(ConnectionName, (provider, _) => MiBusDataSources.Create(
            provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionName),
            ConnectionName,
            MiBusDataSources.BootstrapApplicationName));
        services.AddDbContext<PlatformBootstrapDbContext>((provider, options) => options
            .UseMiBusNpgsql(provider.GetRequiredKeyedService<NpgsqlDataSource>(ConnectionName))
            .AddInterceptors(provider.GetRequiredService<TimestampsInterceptor>()));
        services.AddScoped<IPlatformBootstrapDbContext>(provider => provider.GetRequiredService<PlatformBootstrapDbContext>());
        services.AddScoped<PlatformAdminBootstrapper>();
        return services;
    }
}
