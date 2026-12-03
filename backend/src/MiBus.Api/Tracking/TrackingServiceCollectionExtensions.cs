using System.Text.Json.Serialization;
using FluentValidation;
using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Infrastructure.Tracking;
using MiBus.Infrastructure.Tracking.Poc;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MiBus.Api.Tracking;

internal static class TrackingServiceCollectionExtensions
{
    public static IServiceCollection AddTracking(this IServiceCollection services, IHostEnvironment environment)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new PositionIngestionOptions());
        services.AddSingleton<IValidator<PositionBatch>, PositionBatchValidator>();
        services.AddSingleton<ILiveBusStore, InMemoryLiveBusStore>();
        services.AddSingleton<IBusPositionNotifier, SignalRBusPositionNotifier>();
        services.TryAddSingleton<ActiveShiftCache>();
        services.TryAddSingleton<IActiveShiftCache>(provider => provider.GetRequiredService<ActiveShiftCache>());
        services.AddSingleton<IActiveShiftResolver, ActiveShiftResolver>();
        services.AddSingleton<IPositionIngestionService, PositionIngestionService>();

        if (environment.IsDevelopment())
        {
            services.AddSingleton(sp => new InMemoryPocStats(sp.GetRequiredService<TimeProvider>()));
            services.AddSingleton<IPocStats>(sp => sp.GetRequiredService<InMemoryPocStats>());
            services.AddSingleton<IPositionIngestionObserver>(sp => sp.GetRequiredService<InMemoryPocStats>());
        }
        else
        {
            services.AddSingleton<IPositionIngestionObserver>(NullPositionIngestionObserver.Instance);
        }

        services.AddSignalR()
            .AddJsonProtocol(options =>
            {
                options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                options.PayloadSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
                options.PayloadSerializerOptions.RespectRequiredConstructorParameters = true;
            })
            .AddHubOptions<TrackingHub>(options => options.MaximumReceiveMessageSize = TrackingHub.MaximumReceiveMessageSize);

        return services;
    }
}
