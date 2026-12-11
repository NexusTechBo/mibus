using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using DotNet.Testcontainers.Builders;
using MiBus.Domain;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Testcontainers.Redis;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Live;

public sealed class LiveDegradationTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithRedisDown_ReceptionConfirms_RestIs503_ReadinessIsDegraded_AndItRecoversAlone()
    {
        var port = FreePort();
        await using var redis = new RedisBuilder(RedisImage.Name)
            .WithPortBinding(port, RedisBuilder.RedisPort)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted("redis-cli", "ping"))
            .Build();
        await redis.StartAsync(_ct);
        await using var api = new IdentityApiFactory(database, settings: new Dictionary<string, string>
        {
            ["ConnectionStrings:Redis"] = $"127.0.0.1:{port}{RedisFixture.ClientOptions}",
        });
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var busesPath = $"/public/lines/{driving.Fleet.LineId}/buses";
        await using var passenger = await api.StartReceiverAsync(_ct);
        await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-3), northM: 200)), _ct);
        await passenger.NextLineAsync();

        await redis.StopAsync(_ct);

        var confirmation = await api.SendAsync(driving.Token, Batch(OnRoute(2, api.Clock.Now.AddSeconds(-2), northM: 250)), _ct);
        using var unavailable = await client.GetAsync(busesPath, _ct);
        var problem = await unavailable.Content.ReadAsStringAsync(_ct);
        using var adminUnavailable = await client.GetWithAsync("/admin/live", _ct, bearer: api.PanelToken(driving.Fleet.TenantId));
        using var ready = await client.GetAsync("/health/ready", _ct);
        using var readiness = JsonDocument.Parse(await ready.Content.ReadAsStringAsync(_ct));
        await using var lateJoiner = await api.StartReceiverAsync(_ct);
        var snapshot = await lateJoiner.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);

        Assert.Equal(new(1, 0, 0, 2), confirmation with { Neighbors = null, Progress = null });
        Assert.Equal(driving.Shift.CurrentTrip!.Id, confirmation.Progress?.TripId);
        Assert.False(passenger.HasPendingLine);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        Assert.Equal("5", unavailable.Headers.RetryAfter?.ToString());
        Assert.Contains("live-unavailable", problem, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, adminUnavailable.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Equal("Degraded", readiness.RootElement.GetProperty("status").GetString());
        Assert.Equal("Degraded", readiness.RootElement.GetProperty("checks").GetProperty("redis").GetString());
        Assert.Equal("Healthy", readiness.RootElement.GetProperty("checks").GetProperty("postgres").GetString());
        Assert.Empty(snapshot);

        await redis.StartAsync(_ct);

        var recovered = await EventuallyAsync(() => client.StatusAsync(busesPath, _ct), status => status == HttpStatusCode.OK, _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(5));
        await api.SendAsync(driving.Token, Batch(OnRoute(3, api.Clock.Now.AddSeconds(-1), northM: 300)), _ct);

        Assert.Equal(HttpStatusCode.OK, recovered);
        Assert.Equal(driving.BusId, (await passenger.NextLineAsync()).BusId);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
