using System.Net;
using System.Text.Json;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Identity;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Live;

public sealed class LiveRestTests(PostgresFixture database)
{
    private static readonly string[] PublicFields =
    [
        "busId", "lineId", "direction", "lat", "lng", "speedKmh", "heading", "recordedAt",
        "internalNumber", "plate", "progressM", "routeLengthM", "avgSpeedKmh", "occupancy", "routeId",
    ];

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task PublicLineBuses_ReturnsOnlyPublicFields_WithNoStore()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var outbound = await api.StartDrivingAsync(client, _ct);
        var inbound = await api.StartDrivingAsync(client, _ct, Direction.Inbound, outbound.Fleet);
        await api.SendAsync(outbound.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-2), northM: 600)), _ct);
        await api.SendAsync(inbound.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-1), northM: 900, eastM: 106)), _ct);

        using var both = await client.GetAsync($"/public/lines/{outbound.Fleet.LineId}/buses", _ct);
        using var onlyInbound = await client.GetAsync($"/public/lines/{outbound.Fleet.LineId}/buses?dir=Inbound", _ct);
        using var document = JsonDocument.Parse(await both.Content.ReadAsStringAsync(_ct));
        using var inboundDocument = JsonDocument.Parse(await onlyInbound.Content.ReadAsStringAsync(_ct));

        Assert.Equal(HttpStatusCode.OK, both.StatusCode);
        Assert.Equal("no-store", both.Headers.CacheControl?.ToString());
        var buses = document.RootElement.EnumerateArray().ToList();
        Assert.Equal(2, buses.Count);
        Assert.All(buses, bus => Assert.Equal(PublicFields.Order(), bus.EnumerateObject().Select(p => p.Name).Order()));
        Assert.Equal(["Outbound", "Inbound"], buses.Select(bus => bus.GetProperty("direction").GetString()));
        var single = Assert.Single(inboundDocument.RootElement.EnumerateArray());
        Assert.Equal(inbound.BusId, single.GetProperty("busId").GetGuid());
    }

    [Fact]
    public async Task BusFarFromTheRoute_ReachesPassengersAndCentralWithoutProgress_AndAdminLiveKeepsIt()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var passenger = await api.StartReceiverAsync(_ct);
        await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        await using var panel = await api.StartPanelWithCookieAsync(driving.Fleet.TenantId, _ct);
        await panel.JoinTenantAsync(_ct);
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-10), northM: 1200, eastM: 8)), _ct);
        var onRoute = await passenger.NextLineAsync();
        await panel.NextAsync();

        await api.SendAsync(driving.Token, Batch(OnRoute(2, api.Clock.Now.AddSeconds(-5), northM: 1200, eastM: 400)), _ct);

        var offRoute = await passenger.NextLineAsync();
        var central = await panel.NextAsync();
        var snapshot = Assert.Single(await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct));
        using var response = await client.GetAsync($"/public/lines/{driving.Fleet.LineId}/buses?dir=Outbound", _ct);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));
        var rest = Assert.Single(document.RootElement.EnumerateArray());
        using var admin = await client.GetWithAsync("/admin/live", _ct, bearer: api.PanelToken(driving.Fleet.TenantId));
        var internalView = Assert.Single(await admin.ExpectAsync<AdminLiveBusResponse[]>(HttpStatusCode.OK, _ct));
        Assert.NotNull(onRoute.ProgressM);
        Assert.Null(offRoute.ProgressM);
        Assert.Null(central.ProgressM);
        Assert.Null(snapshot.ProgressM);
        Assert.NotNull(snapshot.RouteLengthM);
        Assert.Equal(JsonValueKind.Null, rest.GetProperty("progressM").ValueKind);
        Assert.InRange(internalView.OffRouteM!.Value, 300.1, 500);
        Assert.NotNull(internalView.ProgressM);
    }

    [Fact]
    public async Task PublicLineBuses_PrivateOrUnknownLine_Is404()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var inactive = await database.CreateLineAsync(_ct, lineActive: false);

        Assert.Equal(HttpStatusCode.NotFound, await client.StatusAsync($"/public/lines/{inactive.LineId}/buses", _ct));
        Assert.Equal(HttpStatusCode.NotFound, await client.StatusAsync($"/public/lines/{Guid.NewGuid()}/buses", _ct));
        Assert.Equal(HttpStatusCode.BadRequest, await client.StatusAsync($"/public/lines/{inactive.LineId}/buses?dir=Ida", _ct));
    }

    [Fact]
    public async Task PublicLineBuses_IsRateLimited()
    {
        await using var api = new IdentityApiFactory(database, settings: new Dictionary<string, string> { ["Public:PermitsPerMinute"] = "2" });
        using var client = api.CreateApiClient();
        var line = await database.CreateLineAsync(_ct);

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            statuses.Add(await client.StatusAsync($"/public/lines/{line.LineId}/buses", _ct));
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public async Task AdminLive_ShowsTheBusesOfTheCentralWithTheDriver_AndIsolatesCentrals()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var foreign = await api.StartDrivingAsync(client, _ct);
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-2), northM: 700, eastM: 40)), _ct);
        await api.SendAsync(foreign.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-1), northM: 700)), _ct);
        var token = api.PanelToken(driving.Fleet.TenantId);

        using var response = await client.GetWithAsync("/admin/live", _ct, bearer: token);
        var buses = await response.ExpectAsync<AdminLiveBusResponse[]>(HttpStatusCode.OK, _ct);
        using var filtered = await client.GetWithAsync($"/admin/live?lineId={driving.Fleet.LineId}&dir=Inbound", _ct, bearer: token);
        var none = await filtered.ExpectAsync<AdminLiveBusResponse[]>(HttpStatusCode.OK, _ct);
        var foreignView = await (await client.GetWithAsync("/admin/live", _ct, bearer: api.PanelToken(foreign.Fleet.TenantId, UserRole.TenantAdmin)))
            .ExpectAsync<AdminLiveBusResponse[]>(HttpStatusCode.OK, _ct);

        var bus = Assert.Single(buses);
        Assert.Equal(driving.BusId, bus.BusId);
        Assert.Equal(driving.Driver.Id, bus.Driver.Id);
        Assert.False(string.IsNullOrWhiteSpace(bus.Driver.FullName));
        Assert.Equal(driving.Shift.Id, bus.ShiftId);
        Assert.Equal(1, bus.TripSequence);
        Assert.Equal(driving.Shift.Line.Code, bus.LineCode);
        Assert.InRange(bus.OffRouteM!.Value, 30, 50);
        Assert.NotNull(bus.ReceivedAt);
        Assert.Empty(none);
        Assert.Equal(foreign.BusId, Assert.Single(foreignView).BusId);
    }

    [Fact]
    public async Task AdminLive_WithDriverTokenOrAnonymous_IsRejected()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);

        Assert.Equal(HttpStatusCode.Forbidden, await client.StatusAsync("/admin/live", _ct, bearer: driving.Token));
        Assert.Equal(HttpStatusCode.Unauthorized, await client.StatusAsync("/admin/live", _ct));
    }

    [Fact]
    public async Task UndefinedDirectionNumber_Is400_AndDoesNotRemoveBuses()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-1), northM: 600)), _ct);
        var token = api.PanelToken(driving.Fleet.TenantId);

        using var publicResponse = await client.GetAsync($"/public/lines/{driving.Fleet.LineId}/buses?dir=5", _ct);
        using var adminResponse = await client.GetWithAsync($"/admin/live?dir=5", _ct, bearer: token);
        using var publicAfter = await client.GetAsync($"/public/lines/{driving.Fleet.LineId}/buses?dir=Outbound", _ct);
        var buses = await publicAfter.ExpectAsync<JsonElement>(HttpStatusCode.OK, _ct);

        var problem = await publicResponse.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("dir", out _));
        Assert.Equal(HttpStatusCode.BadRequest, adminResponse.StatusCode);
        Assert.Single(buses.EnumerateArray());
    }

    [Fact]
    public async Task AdminLive_HidesBusesWhoseShiftIsNoLongerActive()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-1), northM: 600)), _ct);
        await database.ExecuteAsync(
            "UPDATE trips SET ended_at = now() WHERE shift_id = @id AND ended_at IS NULL; UPDATE shifts SET status = 'Ended', ended_at = now() WHERE id = @id",
            driving.Shift.Id,
            _ct);

        using var response = await client.GetWithAsync("/admin/live", _ct, bearer: api.PanelToken(driving.Fleet.TenantId));

        Assert.Empty(await response.ExpectAsync<AdminLiveBusResponse[]>(HttpStatusCode.OK, _ct));
    }
}
