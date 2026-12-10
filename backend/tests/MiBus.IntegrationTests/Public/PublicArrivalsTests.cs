using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using MiBus.Application.Tracking.Contracts;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;

namespace MiBus.IntegrationTests.Public;

public sealed class PublicArrivalsTests(PostgresFixture database)
{
    private const double SlotLatitude = -17.785;
    private const double RouteLengthM = 2000;

    private static readonly string[] TopLevelFields = ["computedAt", "lines", "liveAvailable"];
    private static readonly string[] LineFields = ["centralName", "code", "color", "directions", "lineId", "name"];
    private static readonly string[] DirectionFields = ["busesInService", "direction", "distanceToRouteM", "nextBus", "toName"];
    private static readonly string[] NextBusFields = ["busId", "distanceM", "etaSeconds", "internalNumber", "lat", "lng", "occupancy", "recordedAt"];

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithBuses_ReturnsTheNextBusOfEachNearbyDirection()
    {
        var origin = Origin(0);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await FleetAtAsync(origin, eastM: 50);
        var far = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var near = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var passed = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var now = api.Clock.Now;
        await api.SendAsync(far.Token, TrackingScenario.Batch(OnRoute(origin, 1, now.AddSeconds(-2), eastM: 50, northM: 200)), _ct);
        await api.SendAsync(near.Token, TrackingScenario.Batch(OnRoute(origin, 1, now.AddSeconds(-2), eastM: 50, northM: 600)), _ct);
        await api.SendAsync(passed.Token, TrackingScenario.Batch(OnRoute(origin, 1, now.AddSeconds(-2), eastM: 50, northM: 1500)), _ct);

        using var response = await client.GetAsync(ArrivalsPath(origin, northM: 1000), _ct);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var root = json.RootElement;
        Assert.Equal(TopLevelFields, FieldsOf(root));
        Assert.True(root.GetProperty("liveAvailable").GetBoolean());
        Assert.Equal(now, root.GetProperty("computedAt").GetDateTimeOffset());
        var line = Assert.Single(root.GetProperty("lines").EnumerateArray());
        Assert.Equal(LineFields, FieldsOf(line));
        Assert.Equal(fleet.LineId, line.GetProperty("lineId").GetGuid());
        var directions = line.GetProperty("directions").EnumerateArray().ToList();
        Assert.All(directions, direction => Assert.Equal(DirectionFields, FieldsOf(direction)));
        Assert.Equal(["Outbound", "Inbound"], directions.Select(d => d.GetProperty("direction").GetString()));

        var outbound = directions[0];
        Assert.Equal("La Cancha", outbound.GetProperty("toName").GetString());
        Assert.InRange(outbound.GetProperty("distanceToRouteM").GetInt32(), 45, 55);
        Assert.Equal(3, outbound.GetProperty("busesInService").GetInt32());
        var next = outbound.GetProperty("nextBus");
        Assert.Equal(NextBusFields, FieldsOf(next));
        Assert.Equal(near.BusId, next.GetProperty("busId").GetGuid());
        var distance = next.GetProperty("distanceM").GetInt32();
        Assert.InRange(distance, 380, 420);
        var expectedSeconds = (int)Math.Ceiling(distance / (20 / 3.6));
        Assert.InRange(next.GetProperty("etaSeconds").GetInt32(), expectedSeconds - 1, expectedSeconds + 1);
        Assert.InRange(DecimalsOf(next.GetProperty("lat")), 0, 5);
        Assert.InRange(DecimalsOf(next.GetProperty("lng")), 0, 5);
        Assert.Equal(now.AddSeconds(-2).ToUnixTimeMilliseconds(), next.GetProperty("recordedAt").GetDateTimeOffset().ToUnixTimeMilliseconds());

        var inbound = directions[1];
        Assert.Equal(JsonValueKind.Null, inbound.GetProperty("toName").ValueKind);
        Assert.Equal(0, inbound.GetProperty("busesInService").GetInt32());
        Assert.Equal(JsonValueKind.Null, inbound.GetProperty("nextBus").ValueKind);
    }

    [Fact]
    public async Task WithoutBuses_ListsTheLinesWithZeroBusesAndNoNextBus()
    {
        var origin = Origin(1);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await FleetAtAsync(origin, eastM: 100);

        using var json = JsonDocument.Parse(await client.GetStringAsync(ArrivalsPath(origin, northM: 500), _ct));

        Assert.True(json.RootElement.GetProperty("liveAvailable").GetBoolean());
        var line = Assert.Single(json.RootElement.GetProperty("lines").EnumerateArray());
        Assert.Equal(fleet.LineId, line.GetProperty("lineId").GetGuid());
        Assert.All(line.GetProperty("directions").EnumerateArray(), direction =>
        {
            Assert.Equal(0, direction.GetProperty("busesInService").GetInt32());
            Assert.Equal(JsonValueKind.Null, direction.GetProperty("nextBus").ValueKind);
        });
    }

    [Fact]
    public async Task WithRedisUnavailable_Returns200WithoutLiveData()
    {
        var origin = Origin(2);
        await using var api = new IdentityApiFactory(database, settings: new Dictionary<string, string>
        {
            ["ConnectionStrings:Redis"] = $"127.0.0.1:{UnusedPort()}{RedisFixture.ClientOptions}",
        });
        using var client = api.CreateApiClient();
        var fleet = await FleetAtAsync(origin, eastM: 100);

        using var response = await client.GetAsync(ArrivalsPath(origin, northM: 500), _ct);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(json.RootElement.GetProperty("liveAvailable").GetBoolean());
        var line = Assert.Single(json.RootElement.GetProperty("lines").EnumerateArray());
        Assert.Equal(fleet.LineId, line.GetProperty("lineId").GetGuid());
        var directions = line.GetProperty("directions").EnumerateArray().ToList();
        Assert.Equal(2, directions.Count);
        Assert.All(directions, direction =>
        {
            Assert.Equal(JsonValueKind.Null, direction.GetProperty("busesInService").ValueKind);
            Assert.Equal(JsonValueKind.Null, direction.GetProperty("nextBus").ValueKind);
        });
        Assert.Equal("La Cancha", directions[0].GetProperty("toName").GetString());
    }

    [Fact]
    public async Task WithoutNearbyLines_LiveAvailableStillReflectsRedis()
    {
        var origin = Origin(6);
        await using var down = new IdentityApiFactory(database, settings: new Dictionary<string, string>
        {
            ["ConnectionStrings:Redis"] = $"127.0.0.1:{UnusedPort()}{RedisFixture.ClientOptions}",
        });
        await using var up = new IdentityApiFactory(database);
        using var downClient = down.CreateApiClient();
        using var upClient = up.CreateApiClient();

        using var withoutRedis = JsonDocument.Parse(await downClient.GetStringAsync(ArrivalsPath(origin, northM: 0), _ct));
        using var withRedis = JsonDocument.Parse(await upClient.GetStringAsync(ArrivalsPath(origin, northM: 0), _ct));

        Assert.Empty(withoutRedis.RootElement.GetProperty("lines").EnumerateArray());
        Assert.False(withoutRedis.RootElement.GetProperty("liveAvailable").GetBoolean());
        Assert.Empty(withRedis.RootElement.GetProperty("lines").EnumerateArray());
        Assert.True(withRedis.RootElement.GetProperty("liveAvailable").GetBoolean());
    }

    [Fact]
    public async Task ReturnsAtMostTheTenNearestLines_OrderedByDistance()
    {
        var origin = Origin(3);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var lines = new List<Guid>();
        foreach (var eastM in Enumerable.Range(1, 12).Select(index => index * 100.0))
        {
            lines.Add((await FleetAtAsync(origin, eastM, withInbound: false)).LineId);
        }

        using var json = JsonDocument.Parse(await client.GetStringAsync(ArrivalsPath(origin, northM: 500, radiusM: 2000), _ct));

        var returned = json.RootElement.GetProperty("lines").EnumerateArray().ToList();
        Assert.Equal(lines.Take(10), returned.Select(line => line.GetProperty("lineId").GetGuid()));
        var distances = returned.Select(line => line.GetProperty("directions")[0].GetProperty("distanceToRouteM").GetInt32()).ToList();
        Assert.Equal(distances.Order(), distances);
    }

    [Fact]
    public async Task Radius_DefaultsTo800_AcceptsUpTo2000_AndRejectsMore()
    {
        var origin = Origin(4);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var close = await FleetAtAsync(origin, eastM: 300, withInbound: false);
        var distant = await FleetAtAsync(origin, eastM: 1500, withInbound: false);

        using var byDefault = JsonDocument.Parse(await client.GetStringAsync(ArrivalsPath(origin, northM: 500), _ct));
        using var maximum = JsonDocument.Parse(await client.GetStringAsync(ArrivalsPath(origin, northM: 500, radiusM: 2000), _ct));
        using var tooWide = await client.GetAsync(ArrivalsPath(origin, northM: 500, radiusM: 2001), _ct);
        using var problem = JsonDocument.Parse(await tooWide.Content.ReadAsStringAsync(_ct));

        Assert.Equal([close.LineId], LineIds(byDefault));
        Assert.Equal([close.LineId, distant.LineId], LineIds(maximum));
        Assert.Equal(HttpStatusCode.BadRequest, tooWide.StatusCode);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("radiusM", out _), problem.RootElement.ToString());
    }

    [Theory]
    [InlineData("?lat=-16.5&lng=-68.15", "lat")]
    [InlineData("?lng=-66.15", "lat")]
    [InlineData("?lat=-17.4", "lng")]
    [InlineData("?lat=-17.4&lng=-66.15&radiusM=0", "radiusM")]
    public async Task OutsideTheAreaOrWithoutLocation_Is400(string query, string field)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var response = await client.GetAsync("/public/arrivals" + query, _ct);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty(field, out _), problem.RootElement.ToString());
    }

    [Fact]
    public async Task IsCompressedAndRateLimitedLikeThePublicEndpoints()
    {
        var origin = Origin(5);
        await using var api = new IdentityApiFactory(database, settings: new Dictionary<string, string> { ["Public:PermitsPerMinute"] = "2" });
        using var client = api.CreateApiClient();
        await FleetAtAsync(origin, eastM: 100);
        using var request = new HttpRequestMessage(HttpMethod.Get, ArrivalsPath(origin, northM: 500));
        request.Headers.AcceptEncoding.Add(new System.Net.Http.Headers.StringWithQualityHeaderValue("gzip"));

        using var first = await client.SendAsync(request, _ct);
        using var second = await client.GetAsync(ArrivalsPath(origin, northM: 500), _ct);
        using var third = await client.GetAsync(ArrivalsPath(origin, northM: 500), _ct);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(["gzip"], first.Content.Headers.ContentEncoding);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, third.StatusCode);
    }

    private static (double Longitude, double Latitude) Origin(int slot) =>
        (-66.10 + (slot * 0.05) + (Random.Shared.NextDouble() * 0.01), SlotLatitude);

    private static PositionDto OnRoute((double Longitude, double Latitude) origin, long seq, DateTimeOffset recordedAt, double eastM, double northM) =>
        new(
            seq,
            origin.Latitude + (northM / RouteTestData.MetersPerDegreeLatitude),
            origin.Longitude + RouteTestData.OffsetLongitude(origin.Latitude, eastM),
            5,
            recordedAt,
            20,
            0);

    private static string ArrivalsPath((double Longitude, double Latitude) origin, double northM, int? radiusM = null)
    {
        var radius = radiusM is { } value ? $"&radiusM={value}" : string.Empty;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"/public/arrivals?lat={origin.Latitude + (northM / RouteTestData.MetersPerDegreeLatitude)}&lng={origin.Longitude}{radius}");
    }

    private static string[] FieldsOf(JsonElement element) => [.. element.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];

    private static List<Guid> LineIds(JsonDocument json) =>
        [.. json.RootElement.GetProperty("lines").EnumerateArray().Select(line => line.GetProperty("lineId").GetGuid())];

    private static int DecimalsOf(JsonElement number)
    {
        var text = number.GetRawText();
        var dot = text.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? 0 : text.Length - dot - 1;
    }

    private async Task<TrackingFleet> FleetAtAsync((double Longitude, double Latitude) origin, double eastM, bool withInbound = true)
    {
        var line = await database.CreateLineAsync(_ct);
        var longitude = origin.Longitude + RouteTestData.OffsetLongitude(origin.Latitude, eastM);
        var start = RouteTestData.PointWkt(longitude, origin.Latitude);
        var end = RouteTestData.PointWkt(longitude, origin.Latitude + (RouteLengthM / RouteTestData.MetersPerDegreeLatitude));
        var outbound = await database.InsertRouteWithLandmarksAsync(
            line,
            "Outbound",
            "Published",
            1,
            RouteTestData.Wkt(RouteTestData.NorthwardLine(longitude, origin.Latitude, RouteLengthM)),
            [("La Cancha", end, (int)RouteLengthM), ("Plaza Sucre", start, 0)],
            _ct);
        var inbound = Guid.Empty;
        if (withInbound)
        {
            var backLongitude = longitude + RouteTestData.OffsetLongitude(origin.Latitude, 100);
            inbound = await database.InsertRouteAsync(
                line,
                "Inbound",
                "Published",
                1,
                RouteTestData.Wkt([.. RouteTestData.NorthwardLine(backLongitude, origin.Latitude, RouteLengthM).Reverse()]),
                _ct);
        }

        return new TrackingFleet(line.TenantId, line.LineId, outbound, inbound);
    }

    private static int UnusedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
