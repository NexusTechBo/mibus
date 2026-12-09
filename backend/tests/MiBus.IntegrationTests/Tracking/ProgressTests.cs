using System.Net;
using System.Net.Sockets;
using MiBus.Application.Shifts;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Tracking;

public sealed class ProgressTests(PostgresFixture database)
{
    private const double InboundEastM = 106;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheConfirmationAndTheAssignment_IncludeTheProgressOfTheNewestPosition()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(30));
        var now = api.Clock.Now;

        var result = await api.SendAsync(
            driving.Token,
            Batch(OnRoute(1, now.AddSeconds(-20), northM: 300), OnRoute(2, now.AddSeconds(-10), northM: 500)),
            _ct);
        var assignment = await AssignmentAsync(client, driving.Token);

        var progress = Assert.IsType<BusProgress>(result.Progress);
        Assert.Equal(driving.Shift.CurrentTrip!.Id, progress.TripId);
        Assert.InRange(progress.ProgressM, 480, 520);
        Assert.InRange(progress.RouteLengthM, 1950, 2050);
        Assert.Equal(now.AddSeconds(-10).ToUnixTimeMilliseconds(), progress.RecordedAt.ToUnixTimeMilliseconds());
        var assigned = Assert.IsType<BusProgress>(assignment.Progress);
        Assert.Equal((progress.TripId, progress.ProgressM, progress.RouteLengthM), (assigned.TripId, assigned.ProgressM, assigned.RouteLengthM));
        Assert.Equal(progress.RecordedAt.ToUnixTimeMilliseconds(), assigned.RecordedAt.ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task ABatchWithOnlyLatePositions_ReturnsTheProgressOfTheNewerLivePosition()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        var now = api.Clock.Now;

        var fresh = await api.SendAsync(driving.Token, Batch(OnRoute(10, now.AddSeconds(-10), northM: 800)), _ct);
        var late = await api.SendAsync(driving.Token, Batch(OnRoute(5, now.AddSeconds(-60), northM: 200)), _ct);

        Assert.Equal(new(1, 0, 0, 5), late with { Neighbors = null, Progress = null });
        var newer = Assert.IsType<BusProgress>(fresh.Progress);
        var kept = Assert.IsType<BusProgress>(late.Progress);
        Assert.Equal((newer.TripId, newer.ProgressM, newer.RouteLengthM), (kept.TripId, kept.ProgressM, kept.RouteLengthM));
        Assert.Equal(now.AddSeconds(-10).ToUnixTimeMilliseconds(), kept.RecordedAt.ToUnixTimeMilliseconds());
        Assert.InRange(kept.ProgressM, 780, 820);
    }

    [Fact]
    public async Task WithoutAcceptedPositionsInTheShift_TheProgressIsNull()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var startedAt = api.Clock.Now;
        api.Clock.Advance(TimeSpan.FromMinutes(5));

        var outside = await api.SendAsync(driving.Token, Batch(OnRoute(1, startedAt.AddMinutes(-2), northM: 300)), _ct);
        var inaccurate = await api.SendAsync(
            driving.Token,
            Batch(OnRoute(2, api.Clock.Now.AddSeconds(-5), northM: 300) with { AccuracyM = 500 }),
            _ct);

        Assert.Equal(new(0, 0, 1, 1), outside);
        Assert.Equal(new(0, 0, 1, 2), inaccurate);
    }

    [Fact]
    public async Task AfterEndingTheShift_QueuedPositionsAreAcceptedWithoutProgress()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(10));
        using (var end = await client.PostAsDriverAsync($"/driver/shifts/{driving.Shift.Id}/end", driving.Token, null, _ct))
        {
            Assert.Equal(HttpStatusCode.OK, end.StatusCode);
        }

        var endedAt = api.Clock.Now;
        api.Clock.Advance(TimeSpan.FromMinutes(1));

        var late = await api.SendAsync(driving.Token, Batch(OnRoute(1, endedAt.AddMinutes(-1), northM: 600)), _ct);

        Assert.Equal(new(1, 0, 0, 1, ShiftClosed: true), late);
    }

    [Fact]
    public async Task AfterSwitchingDirection_TheProgressIsOfTheNewTrip_AndTheAssignmentDropsTheOldOne()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(30));
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-5), northM: 1700)), _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(1));
        var switchedAt = api.Clock.Now;
        DriverShiftResponse switched;
        using (var response = await client.PostAsDriverAsync(
                   $"/driver/shifts/{driving.Shift.Id}/trips/switch-direction", driving.Token, new { direction = "Inbound" }, _ct))
        {
            switched = await response.ExpectAsync<DriverShiftResponse>(HttpStatusCode.OK, _ct);
        }

        var beforeNewPositions = await AssignmentAsync(client, driving.Token);
        api.Clock.Advance(TimeSpan.FromSeconds(20));
        var result = await api.SendAsync(
            driving.Token,
            Batch(
                OnRoute(2, switchedAt.AddSeconds(-10), northM: 1800),
                OnRoute(3, api.Clock.Now.AddSeconds(-5), northM: 1500, eastM: InboundEastM)),
            _ct);
        var afterNewPositions = await AssignmentAsync(client, driving.Token);

        var newTrip = switched.CurrentTrip!.Id;
        Assert.NotEqual(driving.Shift.CurrentTrip!.Id, newTrip);
        Assert.Null(beforeNewPositions.Progress);
        Assert.Equal(newTrip, result.Progress!.TripId);
        Assert.InRange(result.Progress.ProgressM, 400, 600);
        Assert.Equal(newTrip, afterNewPositions.Progress!.TripId);
    }

    [Fact]
    public async Task WithoutRedis_TheConfirmationKeepsTheProgress_AndTheAssignmentHasNone()
    {
        await using var api = new IdentityApiFactory(database, settings: new Dictionary<string, string>
        {
            ["ConnectionStrings:Redis"] = $"127.0.0.1:{FreePort()}{RedisFixture.ClientOptions}",
        });
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(30));

        var result = await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-5), northM: 700)), _ct);
        var assignment = await AssignmentAsync(client, driving.Token);

        Assert.Equal(driving.Shift.CurrentTrip!.Id, result.Progress!.TripId);
        Assert.InRange(result.Progress.ProgressM, 680, 720);
        Assert.NotNull(assignment.ActiveShift);
        Assert.Null(assignment.Progress);
        Assert.Null(assignment.Neighbors);
    }

    private async Task<DriverAssignmentResponse> AssignmentAsync(HttpClient client, string token)
    {
        using var response = await client.GetWithAsync("/driver/me/assignment", _ct, bearer: token);
        return await response.ExpectAsync<DriverAssignmentResponse>(HttpStatusCode.OK, _ct);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
