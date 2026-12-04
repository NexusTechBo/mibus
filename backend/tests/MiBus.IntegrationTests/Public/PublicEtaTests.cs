using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using MiBus.Domain;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Public;

public sealed class PublicEtaTests(PostgresFixture database)
{
    private static readonly string[] TopLevelFields =
        ["buses", "computedAt", "direction", "distanceToRouteM", "farFromRoute", "lineId", "passengerProgressM", "routeId", "routeLengthM"];

    private static readonly string[] BusFields =
        ["busId", "distanceM", "etaSeconds", "internalNumber", "occupancy", "plate", "progressM", "recordedAt", "routeId", "speedKmhUsed"];

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task PassengerOnTheRoute_GetsTheBusesBehindOrderedByEta()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var far = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var middle = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var near = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var ahead = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var now = api.Clock.Now;
        await api.SendAsync(far.Token, Batch(OnRoute(1, now.AddSeconds(-2), northM: 200)), _ct);
        await api.SendAsync(middle.Token, Batch(OnRoute(1, now.AddSeconds(-2), northM: 600)), _ct);
        await api.SendAsync(near.Token, Batch(OnRoute(1, now.AddSeconds(-2), northM: 1000)), _ct);
        await api.SendAsync(ahead.Token, Batch(OnRoute(1, now.AddSeconds(-2), northM: 1800)), _ct);

        using var response = await client.GetAsync(EtaPath(fleet.LineId, "Outbound", northM: 1400), _ct);
        using var eta = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var root = eta.RootElement;
        Assert.Equal(TopLevelFields, root.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal((fleet.LineId, "Outbound", fleet.OutboundRouteId, false), (
            root.GetProperty("lineId").GetGuid(),
            root.GetProperty("direction").GetString(),
            root.GetProperty("routeId").GetGuid(),
            root.GetProperty("farFromRoute").GetBoolean()));
        Assert.InRange(root.GetProperty("passengerProgressM").GetInt32(), 1260, 1540);
        var buses = root.GetProperty("buses").EnumerateArray().ToList();
        Assert.All(buses, bus => Assert.Equal(BusFields, bus.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
        Assert.Equal([near.BusId, middle.BusId, far.BusId], buses.Select(bus => bus.GetProperty("busId").GetGuid()));
        foreach (var (bus, expectedM) in buses.Zip(new[] { 400.0, 800.0, 1200.0 }))
        {
            var distance = bus.GetProperty("distanceM").GetInt32();
            Assert.InRange(distance, expectedM * 0.9, expectedM * 1.1);
            Assert.Equal(20.0, bus.GetProperty("speedKmhUsed").GetDouble());
            var expectedSeconds = (int)Math.Ceiling(distance / (20 / 3.6));
            Assert.InRange(bus.GetProperty("etaSeconds").GetInt32(), expectedSeconds - 1, expectedSeconds + 1);
        }
    }

    [Fact]
    public async Task WithoutBuses_ReturnsAnEmptyListAndNullRouteData()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);

        using var eta = JsonDocument.Parse(await client.GetStringAsync(EtaPath(fleet.LineId, "Inbound", northM: 500), _ct));

        Assert.Empty(eta.RootElement.GetProperty("buses").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, eta.RootElement.GetProperty("routeId").ValueKind);
        Assert.Equal(JsonValueKind.Null, eta.RootElement.GetProperty("passengerProgressM").ValueKind);
    }

    [Fact]
    public async Task Errors_PrivateLineIs404_OutsideTheAreaOrWithoutDirIs400()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var inactive = await database.CreateLineAsync(_ct, lineActive: false);

        using var unknown = await client.GetAsync(EtaPath(Guid.NewGuid(), "Outbound", northM: 100), _ct);
        using var hidden = await client.GetAsync(EtaPath(inactive.LineId, "Outbound", northM: 100), _ct);
        using var outside = await client.GetAsync($"/public/lines/{fleet.LineId}/eta?dir=Outbound&lat=-16.5&lng=-68.15", _ct);
        using var withoutDir = await client.GetAsync(EtaPath(fleet.LineId, null, northM: 100), _ct);
        using var outsideProblem = JsonDocument.Parse(await outside.Content.ReadAsStringAsync(_ct));
        using var dirProblem = JsonDocument.Parse(await withoutDir.Content.ReadAsStringAsync(_ct));

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, outside.StatusCode);
        Assert.True(outsideProblem.RootElement.GetProperty("errors").TryGetProperty("lat", out _));
        Assert.Equal(HttpStatusCode.BadRequest, withoutDir.StatusCode);
        Assert.True(dirProblem.RootElement.GetProperty("errors").TryGetProperty("dir", out _));
    }

    [Fact]
    public async Task WithRedisUnavailable_Returns503LiveUnavailable()
    {
        await using var api = new IdentityApiFactory(database, settings: new Dictionary<string, string>
        {
            ["ConnectionStrings:Redis"] = $"127.0.0.1:{UnusedPort()}{RedisFixture.ClientOptions}",
        });
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);

        using var response = await client.GetAsync(EtaPath(fleet.LineId, "Outbound", northM: 100), _ct);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("live-unavailable", problem.RootElement.GetProperty("type").GetString());
        Assert.NotNull(response.Headers.RetryAfter);
    }

    private static string EtaPath(Guid lineId, string? direction, double northM)
    {
        var passenger = OnRoute(0, DateTimeOffset.UtcNow, northM);
        var dir = direction is null ? string.Empty : $"dir={direction}&";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"/public/lines/{lineId}/eta?{dir}lat={passenger.Lat}&lng={passenger.Lng}");
    }

    private static int UnusedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
