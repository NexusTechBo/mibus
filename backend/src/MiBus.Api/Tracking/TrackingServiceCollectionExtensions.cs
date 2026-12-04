using System.Text.Json.Serialization;
using FluentValidation;
using MiBus.Api.Auth;
using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Application.Tracking.Live;
using MiBus.Application.Tracking.Projection;
using MiBus.Infrastructure.Tracking.Live;
using MiBus.Infrastructure.Tracking.Poc;
using Microsoft.AspNetCore.SignalR.StackExchangeRedis;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace MiBus.Api.Tracking;

internal static class TrackingServiceCollectionExtensions
{
    public const string UseRedisBackplaneKey = "SignalR:UseRedisBackplane";

    private const string MissingRedisMessage =
        "Configure ConnectionStrings:Redis (por ejemplo redis.interno:6379,abortConnect=false): " +
        "el estado vivo de los buses y la difusión entre nodos dependen de Redis.";

    public static IServiceCollection AddTracking(this IServiceCollection services, IHostEnvironment environment, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new PositionIngestionOptions());
        services.AddOptions<LiveBusOptions>()
            .BindConfiguration(LiveBusOptions.Section)
            .Validate(options => options.IsValid, $"{LiveBusOptions.Section} tiene valores inválidos.")
            .ValidateOnStart();
        services.AddOptions<ProjectionOptions>()
            .BindConfiguration(ProjectionOptions.Section)
            .Validate(options => options.IsValid, $"{ProjectionOptions.Section} tiene valores inválidos.")
            .ValidateOnStart();
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<LiveBusOptions>>().Value);
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<ProjectionOptions>>().Value);

        var redis = services.AddLiveState();
        if (!environment.IsDevelopment() && !BuildTimeOpenApi.IsGeneratingDocument)
        {
            redis.Validate(options => options.HasConnectionString, MissingRedisMessage).ValidateOnStart();
        }

        services.AddSingleton<IValidator<PositionBatch>, PositionBatchValidator>();
        services.AddSingleton<ILiveBusNotifier, SignalRLiveBusNotifier>();
        services.TryAddSingleton<ActiveShiftCache>();
        services.TryAddSingleton<IActiveShiftCache>(provider => provider.GetRequiredService<ActiveShiftCache>());
        services.AddSingleton<IActiveShiftResolver, ActiveShiftResolver>();
        services.AddSingleton<IRouteGeometryReader, RouteGeometryReader>();
        services.AddSingleton<RouteProjectionCache>();
        services.AddSingleton<IRouteProjectionSource>(provider => provider.GetRequiredService<RouteProjectionCache>());
        services.AddSingleton<IShiftLiveEvents, ShiftLiveEvents>();
        services.AddSingleton<IPositionIngestionService, PositionIngestionService>();
        services.AddScoped<AdminLiveService>();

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

        var signalR = services.AddSignalR()
            .AddJsonProtocol(options =>
            {
                options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                options.PayloadSerializerOptions.NumberHandling = JsonNumberHandling.Strict;
                options.PayloadSerializerOptions.RespectRequiredConstructorParameters = true;
            })
            .AddHubOptions<TrackingHub>(options => options.MaximumReceiveMessageSize = TrackingHub.MaximumReceiveMessageSize);

        if (configuration.GetValue<bool>(UseRedisBackplaneKey))
        {
            signalR.AddStackExchangeRedis();
            services.AddOptions<RedisOptions>().Configure<RedisConnection>((options, connection) =>
            {
                options.Configuration.ChannelPrefix = RedisChannel.Literal(connection.KeyPrefix + "signalr");
                options.ConnectionFactory = async _ => await connection.GetAsync()
                    ?? throw new InvalidOperationException(MissingRedisMessage);
            });
        }

        return services;
    }
}
