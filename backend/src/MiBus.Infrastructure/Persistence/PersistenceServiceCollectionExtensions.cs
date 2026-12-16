using MiBus.Application.Persistence;
using MiBus.Application.Platform;
using MiBus.Application.Public;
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
        services.AddKeyedSingleton(MiBusDataSources.PublicKey, (provider, _) => MiBusDataSources.Create(
            provider.GetRequiredService<IConfiguration>().GetConnectionString(MiBusDataSources.PublicKey),
            MiBusDataSources.PublicKey,
            MiBusDataSources.PublicApplicationName));

        services.AddDbContext<MiBusDbContext>((provider, options) => options
            .UseMiBusNpgsql(provider.GetRequiredKeyedService<NpgsqlDataSource>(MiBusDataSources.AppKey))
            .AddInterceptors(provider.GetRequiredService<TimestampsInterceptor>()));
        services.AddScoped<IAppDbContext>(provider => provider.GetRequiredService<MiBusDbContext>());
        services.AddScoped<IRowLocks, RowLocks>();
        services.TryAddSingleton<PostgresReadinessProbe>();
        services.TryAddSingleton<PositionPartitionProbe>();

        services.AddDbContext<PlatformDbContext>((provider, options) => options
            .UseMiBusNpgsql(provider.GetRequiredKeyedService<NpgsqlDataSource>(MiBusDataSources.PlatformKey))
            .AddInterceptors(provider.GetRequiredService<TimestampsInterceptor>()));
        services.AddScoped<IPlatformDbContext>(provider => provider.GetRequiredService<PlatformDbContext>());
        services.AddScoped<IPlatformRowLocks, PlatformRowLocks>();

        services.AddDbContext<PublicDbContext>((provider, options) => options
            .UseMiBusNpgsql(provider.GetRequiredKeyedService<NpgsqlDataSource>(MiBusDataSources.PublicKey))
            .UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));
        services.AddScoped<IPublicDbContext>(provider => provider.GetRequiredService<PublicDbContext>());

        return services;
    }
}
