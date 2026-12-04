using MiBus.Application.Tracking;
using MiBus.Application.Tracking.History;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiBus.Infrastructure.Tracking.History;

public static class PositionHistoryServiceCollectionExtensions
{
    public static IServiceCollection AddPositionHistoryWriter(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddOptions<PositionHistoryOptions>()
            .BindConfiguration(PositionHistoryOptions.Section)
            .Validate(options => options.IsValid, $"{PositionHistoryOptions.Section} tiene valores inválidos.")
            .ValidateOnStart();
        services.TryAddSingleton<IPositionRowStore>(provider => new NpgsqlPositionRowStore(provider));
        services.AddSingleton(provider => new PositionHistoryWriter(
            provider.GetRequiredService<IPositionRowStore>(),
            provider.GetRequiredService<IOptions<PositionHistoryOptions>>().Value,
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<PositionHistoryWriter>>()));
        services.AddSingleton<IPositionIngestionObserver>(provider => provider.GetRequiredService<PositionHistoryWriter>());
        services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<PositionHistoryWriter>());
        return services;
    }

    public static IServiceCollection AddPositionHistoryStatusPublisher(this IServiceCollection services)
    {
        services.AddSingleton<PositionHistoryStatusPublisher>();
        services.AddSingleton<IHostedService>(provider => provider.GetRequiredService<PositionHistoryStatusPublisher>());
        return services;
    }

    public static IServiceCollection AddPositionHistoryQueries(this IServiceCollection services)
    {
        services.TryAddScoped<IPositionHistory, PositionHistoryQueries>();
        return services;
    }
}
