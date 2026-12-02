using MiBus.Application.Persistence;
using MiBus.Application.Platform;
using MiBus.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace MiBus.Infrastructure.Persistence;

public static class PersistenceServiceCollectionExtensions
{
    public static IServiceCollection AddMiBusPersistence(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<TimestampsInterceptor>();

        services.AddKeyedSingleton(MiBusDataSources.AppKey, (provider, _) => MiBusDataSources.Create(
            provider.GetRequiredService<IConfiguration>().GetConnectionString(MiBusDataSources.AppKey),
            MiBusDataSources.AppKey,
            MiBusDataSources.AppApplicationName));
        services.AddKeyedSingleton(MiBusDataSources.PlatformKey, (provider, _) => MiBusDataSources.Create(
            provider.GetRequiredService<IConfiguration>().GetConnectionString(MiBusDataSources.PlatformKey),
            MiBusDataSources.PlatformKey,
            MiBusDataSources.PlatformApplicationName));

        services.AddDbContext<MiBusDbContext>((provider, options) => options
            .UseMiBusNpgsql(provider.GetRequiredKeyedService<NpgsqlDataSource>(MiBusDataSources.AppKey))
            .AddInterceptors(provider.GetRequiredService<TimestampsInterceptor>()));
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<MiBusDbContext>());

        services.AddDbContext<PlatformDbContext>((provider, options) => options
            .UseMiBusNpgsql(provider.GetRequiredKeyedService<NpgsqlDataSource>(MiBusDataSources.PlatformKey))
            .AddInterceptors(provider.GetRequiredService<TimestampsInterceptor>()));
        services.AddScoped<IPlatformDbContext>(provider => provider.GetRequiredService<PlatformDbContext>());

        return services;
    }
}
