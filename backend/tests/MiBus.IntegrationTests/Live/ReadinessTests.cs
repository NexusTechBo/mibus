using System.Net;
using System.Text.Json;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Live;

public sealed class ReadinessTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Ready_WithPostgresAndRedisUp_IsHealthy()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var response = await client.GetAsync("/health/ready", _ct);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", body.RootElement.GetProperty("status").GetString());
        Assert.Equal("Healthy", body.RootElement.GetProperty("checks").GetProperty("postgres").GetString());
        Assert.Equal("Healthy", body.RootElement.GetProperty("checks").GetProperty("redis").GetString());
        Assert.Equal("Healthy", body.RootElement.GetProperty("checks").GetProperty("positions-partitions").GetString());
    }

    [Fact]
    public async Task Ready_WithoutNextMonthsPositionsPartition_IsDegraded()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        api.Clock.Advance(TimeSpan.FromDays(400));

        using var response = await client.GetAsync("/health/ready", _ct);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Degraded", body.RootElement.GetProperty("status").GetString());
        Assert.Equal("Degraded", body.RootElement.GetProperty("checks").GetProperty("positions-partitions").GetString());
    }

    [Fact]
    public async Task Ready_WithoutPostgres_Is503_AndLivenessStaysHealthy()
    {
        await using var api = new IdentityApiFactory(database, settings: new Dictionary<string, string>
        {
            ["ConnectionStrings:App"] = "Host=127.0.0.1;Port=1;Database=mibus;Username=mibus_app;Password=x;Timeout=2",
        });
        using var client = api.CreateApiClient();

        using var ready = await client.GetAsync("/health/ready", _ct);
        using var body = JsonDocument.Parse(await ready.Content.ReadAsStringAsync(_ct));
        using var live = await client.GetAsync("/health", _ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        Assert.Equal("Unhealthy", body.RootElement.GetProperty("checks").GetProperty("postgres").GetString());
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
    }

    [Fact]
    public async Task Startup_WithAnInvalidRedisConnectionString_Fails()
    {
        await using var api = new IdentityApiFactory(database, settings: new Dictionary<string, string>
        {
            ["ConnectionStrings:Redis"] = "localhost:6379,opcionQueNoExiste=1",
        });

        var error = Assert.ThrowsAny<Exception>(() => api.CreateApiClient());

        Assert.Contains("ConnectionStrings:Redis", error.ToString(), StringComparison.Ordinal);
    }
}
