using MiBus.Application.Alerts;
using MiBus.Application.Platform.Maintenance;
using MiBus.Application.Shifts;
using MiBus.Application.Tenancy;
using MiBus.Application.Tracking.Live;
using MiBus.Infrastructure.Alerts;
using MiBus.Infrastructure.Persistence;
using MiBus.Infrastructure.Tracking.History;
using MiBus.Infrastructure.Tracking.Live;
using MiBus.Worker.Jobs;
using MiBus.Worker.Tenancy;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace MiBus.Worker;

public static class WorkerServiceCollectionExtensions
{
    public static IServiceCollection AddMiBusWorker(this IServiceCollection services, bool withSchedules = true)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<WorkerTenantContext>();
        services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<WorkerTenantContext>());
        services.AddScoped<ITenantContextOverride>(provider => provider.GetRequiredService<WorkerTenantContext>());
        services.AddMiBusPersistence();
        services.AddPositionHistoryQueries();
        services.AddPositionPartitionMaintenance();
        services.AddPlatformMaintenance();
        services.AddAlertStore();

        services.AddLiveState();
        AddOptions<LiveBusOptions>(services, LiveBusOptions.Section, options => options.IsValid);
        AddOptions<ShiftAutoCloseOptions>(services, ShiftAutoCloseOptions.Section, options => options.IsValid);
        AddOptions<TripDistanceOptions>(services, TripDistanceOptions.Section, options => options.IsValid);
        AddOptions<PartitionJobOptions>(services, PartitionJobOptions.Section, options => options.IsValid);
        AddOptions<RefreshTokenJobOptions>(services, RefreshTokenJobOptions.Section, options => options.IsValid);
        AddOptions<AlertDetectionOptions>(services, AlertDetectionOptions.Section, options => options.IsValid);

        services.AddSingleton<IShiftClosurePublisher, RelayShiftClosurePublisher>();
        services.AddScoped<ShiftAutoCloser>();
        services.AddScoped<TripDistanceService>();
        services.AddScoped<AlertDetector>();
        services.AddSingleton<TenantJobRunner>();
        services.AddSingleton<PositionsPartitionJob>();
        services.AddSingleton<RefreshTokenPurgeJob>();
        services.AddSingleton<ShiftAutoCloseJob>();
        services.AddSingleton<TripDistanceJob>();
        services.AddSingleton<AlertDetectionJob>();

        if (withSchedules)
        {
            services.AddHostedService(provider => provider.GetRequiredService<PositionsPartitionJob>());
            services.AddHostedService(provider => provider.GetRequiredService<RefreshTokenPurgeJob>());
            services.AddHostedService(provider => provider.GetRequiredService<ShiftAutoCloseJob>());
            services.AddHostedService(provider => provider.GetRequiredService<TripDistanceJob>());
            services.AddHostedService(provider => provider.GetRequiredService<AlertDetectionJob>());
        }

        return services;
    }

    private static void AddOptions<T>(IServiceCollection services, string section, Func<T, bool> isValid)
        where T : class
    {
        services.AddOptions<T>()
            .BindConfiguration(section)
            .Validate(isValid, $"{section} tiene valores inválidos.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<T>>().Value);
    }
}
