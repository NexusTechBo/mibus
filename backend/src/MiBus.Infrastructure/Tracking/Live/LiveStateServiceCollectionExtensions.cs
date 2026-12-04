using MiBus.Application.Tracking.Live;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace MiBus.Infrastructure.Tracking.Live;

public static class LiveStateServiceCollectionExtensions
{
    public const string InvalidConnectionStringMessage =
        "ConnectionStrings:Redis no es una cadena de conexión válida de StackExchange.Redis (por ejemplo localhost:6379,abortConnect=false).";

    public static OptionsBuilder<RedisConnectionOptions> AddLiveState(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        var redis = services.AddOptions<RedisConnectionOptions>()
            .Configure<IConfiguration>((options, configuration) =>
            {
                options.ConnectionString = configuration.GetConnectionString(RedisConnectionOptions.ConnectionStringName);
                var prefix = configuration[$"{RedisConnectionOptions.Section}:KeyPrefix"];
                options.KeyPrefix = string.IsNullOrWhiteSpace(prefix) ? RedisConnectionOptions.DefaultKeyPrefix : prefix;
            })
            .Validate(options => options.HasValidConnectionString, InvalidConnectionStringMessage)
            .ValidateOnStart();
        services.TryAddSingleton(provider => new RedisConnection(provider.GetRequiredService<IOptions<RedisConnectionOptions>>().Value));
        services.TryAddSingleton<ILiveBusStore, RedisLiveBusStore>();
        return redis;
    }
}
