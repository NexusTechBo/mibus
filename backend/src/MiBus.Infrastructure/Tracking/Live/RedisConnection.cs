using StackExchange.Redis;

namespace MiBus.Infrastructure.Tracking.Live;

public sealed class RedisConnectionOptions
{
    public const string Section = "Redis";

    public const string ConnectionStringName = "Redis";

    public const string DefaultKeyPrefix = "mibus:v1:";

    public string? ConnectionString { get; set; }

    public string KeyPrefix { get; set; } = DefaultKeyPrefix;

    public bool HasConnectionString => !string.IsNullOrWhiteSpace(ConnectionString);

    public bool HasValidConnectionString
    {
        get
        {
            if (!HasConnectionString)
            {
                return true;
            }

            try
            {
                return ParseConfiguration(ConnectionString!).EndPoints.Count > 0;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (RedisConnectionException)
            {
                return false;
            }
        }
    }

    public static ConfigurationOptions ParseConfiguration(string connectionString) => ConfigurationOptions.Parse(connectionString);
}

public sealed class RedisConnection : IAsyncDisposable
{
    private readonly RedisConnectionOptions _options;
    private readonly Func<ConfigurationOptions, Task<IConnectionMultiplexer?>> _connect;
    private readonly Lock _lock = new();
    private Task<IConnectionMultiplexer?>? _connection;

    public RedisConnection(RedisConnectionOptions options)
        : this(options, async configuration => await ConnectionMultiplexer.ConnectAsync(configuration))
    {
    }

    internal RedisConnection(RedisConnectionOptions options, Func<ConfigurationOptions, Task<IConnectionMultiplexer?>> connect)
    {
        _options = options;
        _connect = connect;
    }

    public string KeyPrefix => _options.KeyPrefix;

    public bool IsConfigured => _options.HasConnectionString;

    public async Task<IConnectionMultiplexer?> GetAsync()
    {
        if (!_options.HasConnectionString)
        {
            return null;
        }

        Task<IConnectionMultiplexer?> connection;
        lock (_lock)
        {
            if (_connection is null || _connection.IsFaulted || _connection.IsCanceled)
            {
                _connection = ConnectAsync();
            }

            connection = _connection;
        }

        try
        {
            return await connection;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    public async Task<IDatabase?> GetDatabaseAsync()
    {
        var connection = await GetAsync();
        return connection?.GetDatabase();
    }

    public async Task<bool> PingAsync(CancellationToken cancellationToken)
    {
        var database = await GetDatabaseAsync().WaitAsync(cancellationToken);
        if (database is null)
        {
            return false;
        }

        try
        {
            await database.PingAsync().WaitAsync(cancellationToken);
            return true;
        }
        catch (Exception exception) when (RedisFailures.IsTransient(exception))
        {
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        Task<IConnectionMultiplexer?>? connection;
        lock (_lock)
        {
            connection = _connection;
        }

        if (connection is { IsCompletedSuccessfully: true } && await connection is { } multiplexer)
        {
            await multiplexer.DisposeAsync();
        }
    }

    private async Task<IConnectionMultiplexer?> ConnectAsync()
    {
        var configuration = RedisConnectionOptions.ParseConfiguration(_options.ConnectionString!);
        configuration.AbortOnConnectFail = false;
        configuration.BacklogPolicy = BacklogPolicy.FailFast;
        return await _connect(configuration);
    }
}

internal static class RedisFailures
{
    public static bool IsTransient(Exception exception) =>
        exception is RedisException or RedisTimeoutException or TimeoutException or ObjectDisposedException;
}
