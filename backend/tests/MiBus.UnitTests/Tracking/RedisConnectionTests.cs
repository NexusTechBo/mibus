using MiBus.Infrastructure.Tracking.Live;
using StackExchange.Redis;

namespace MiBus.UnitTests.Tracking;

public sealed class RedisConnectionTests
{
    [Fact]
    public async Task GetAsync_AfterAFailedConnection_TriesAgain()
    {
        var attempts = 0;
        await using var connection = new RedisConnection(
            new RedisConnectionOptions { ConnectionString = "localhost:6379" },
            _ => ++attempts == 1
                ? throw new RedisConnectionException(ConnectionFailureType.UnableToConnect, "sin Redis")
                : Task.FromResult<IConnectionMultiplexer?>(null));

        Assert.Null(await connection.GetAsync());
        Assert.Null(await connection.GetAsync());
        Assert.Null(await connection.GetAsync());

        Assert.Equal(2, attempts);
    }

    [Theory]
    [InlineData("localhost:6379,abortConnect=false,connectTimeout=2000", true)]
    [InlineData(null, true)]
    [InlineData("localhost:6379,noExiste=1", false)]
    [InlineData("abortConnect=false", false)]
    public void ConnectionString_IsValidatedAtStartup(string? connectionString, bool valid)
    {
        Assert.Equal(valid, new RedisConnectionOptions { ConnectionString = connectionString }.HasValidConnectionString);
    }
}
