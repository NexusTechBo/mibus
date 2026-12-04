using MiBus.Application.Tracking.Live;
using MiBus.Infrastructure.Tracking.Live;
using Microsoft.Extensions.Logging.Abstractions;
using Testcontainers.Redis;

[assembly: AssemblyFixture(typeof(MiBus.IntegrationTests.Database.RedisFixture))]

namespace MiBus.IntegrationTests.Database;

public sealed class RedisFixture : IAsyncLifetime
{
    public const string ClientOptions = ",abortConnect=false,connectTimeout=5000,syncTimeout=5000,asyncTimeout=5000";

    private static RedisFixture? _current;

    private readonly RedisContainer _container = new RedisBuilder(RedisImage.Name).Build();

    public static RedisFixture Current => _current ?? throw new InvalidOperationException("El contenedor de Redis no se inició.");

    public string ConnectionString => _container.GetConnectionString() + ClientOptions;

    public static string NewKeyPrefix() => $"mibus:test:{Guid.NewGuid():N}:";

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        _current = this;
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    public RedisConnection CreateConnection(string? keyPrefix = null) =>
        new(new RedisConnectionOptions { ConnectionString = ConnectionString, KeyPrefix = keyPrefix ?? NewKeyPrefix() });

    public static RedisLiveBusStore CreateStore(RedisConnection connection, TimeProvider timeProvider, LiveBusOptions? options = null) =>
        new(connection, options ?? new LiveBusOptions(), timeProvider, NullLogger<RedisLiveBusStore>.Instance);
}
