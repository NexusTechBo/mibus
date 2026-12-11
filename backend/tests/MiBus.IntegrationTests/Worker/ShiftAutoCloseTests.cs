using System.Net;
using System.Text.Json;
using MiBus.Api.Tracking;
using MiBus.Application.Common;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Infrastructure.Tracking.Live;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Worker;

public sealed class ShiftAutoCloseTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Inactivity_ClosesTheShiftAtItsLastPosition_AuditsIt_AndTheApiStopsAcceptingPositions()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var passenger = await api.StartReceiverAsync(_ct);
        await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        var lastRecorded = api.Clock.Now.AddSeconds(-1);
        await api.SendAsync(driving.Token, Batch(OnRoute(1, lastRecorded.AddSeconds(-5), northM: 100), OnRoute(2, lastRecorded, northM: 150)), _ct);
        await passenger.NextLineAsync();
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 2, _ct);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);

        api.Clock.Advance(TimeSpan.FromMinutes(59));
        var early = await worker.AutoCloseAsync(driving.Fleet.TenantId, _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        var summary = await worker.AutoCloseAsync(driving.Fleet.TenantId, _ct);
        var again = await worker.AutoCloseAsync(driving.Fleet.TenantId, _ct);

        var removed = await passenger.NextRemovedAsync();
        var error = await Assert.ThrowsAsync<HubException>(() =>
            api.SendAsync(api.TokenFor(driving.Driver), Batch(OnRoute(3, api.Clock.Now.AddSeconds(-1), northM: 200)), _ct));
        var audit = Assert.Single(await database.AuditAsync(driving.Shift.Id, _ct), row => row.Action == "shift.auto_closed");
        using var data = JsonDocument.Parse(audit.Data);
        var trips = await database.AdminListAsync(
            "SELECT ended_at FROM trips WHERE shift_id = @id", driving.Shift.Id, reader => reader.GetFieldValue<DateTimeOffset>(0), _ct);

        Assert.Equal(new(0, 0), early);
        Assert.Equal(new(1, 0), summary);
        Assert.Equal(new(0, 0), again);
        var (status, endedAt) = await StatusAsync(driving.Shift.Id);
        Assert.Equal("AutoClosed", status);
        Assert.Equal(lastRecorded.ToUnixTimeMilliseconds(), endedAt.ToUnixTimeMilliseconds());
        Assert.Equal(endedAt, Assert.Single(trips));
        Assert.Equal(new BusRemoved(driving.BusId, driving.Fleet.LineId, Direction.Outbound, BusRemovedReason.ShiftEnded), removed);
        Assert.Contains(TrackingHub.NoActiveShiftPrefix.Trim(), error.Message, StringComparison.Ordinal);
        Assert.Equal("Inactivity", data.RootElement.GetProperty("reason").GetString());
        Assert.Equal(driving.BusId, data.RootElement.GetProperty("busId").GetGuid());
        Assert.Equal(driving.Driver.Id, data.RootElement.GetProperty("driverId").GetGuid());
        Assert.Equal(lastRecorded.ToUnixTimeMilliseconds(), data.RootElement.GetProperty("lastPositionAt").GetDateTimeOffset().ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task Inactivity_WithoutAnyPosition_EndsAtTheStart()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);

        api.Clock.Advance(TimeSpan.FromMinutes(61));
        var summary = await worker.AutoCloseAsync(driving.Fleet.TenantId, _ct);

        Assert.Equal(new(1, 0), summary);
        var (status, endedAt) = await StatusAsync(driving.Shift.Id);
        Assert.Equal(("AutoClosed", driving.Shift.StartedAt.ToUnixTimeMilliseconds()), (status, endedAt.ToUnixTimeMilliseconds()));
    }

    [Fact]
    public async Task DailyCutoff_ClosesShiftsStartedBefore3InLaPaz_At3()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(30));
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-1), northM: 100)), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 1, _ct);
        var cut = BoliviaTime.NextOccurrence(api.Clock.Now, new TimeOnly(3, 0));
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);

        api.Clock.Advance(cut - api.Clock.Now + TimeSpan.FromMinutes(5));
        var summary = await worker.AutoCloseAsync(driving.Fleet.TenantId, _ct);

        var (status, endedAt) = await StatusAsync(driving.Shift.Id);
        var audit = Assert.Single(await database.AuditAsync(driving.Shift.Id, _ct), row => row.Action == "shift.auto_closed");
        using var data = JsonDocument.Parse(audit.Data);
        Assert.Equal(new(0, 1), summary);
        Assert.Equal(("AutoClosed", cut), (status, endedAt));
        Assert.Equal("DailyCutoff", data.RootElement.GetProperty("reason").GetString());
        Assert.Equal(JsonValueKind.String, data.RootElement.GetProperty("lastPositionAt").ValueKind);
    }

    [Fact]
    public async Task RaceWithTheDriverEndingTheShift_ClosesItOnlyOnce()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        api.Clock.Advance(TimeSpan.FromMinutes(61));

        var end = client.PostAsDriverAsync($"/driver/shifts/{driving.Shift.Id}/end", api.TokenFor(driving.Driver), null, _ct);
        var auto = worker.AutoCloseAsync(driving.Fleet.TenantId, _ct);
        await Task.WhenAll(end, auto);
        using var endResponse = await end;

        var (status, _) = await StatusAsync(driving.Shift.Id);
        var audits = (await database.AuditAsync(driving.Shift.Id, _ct)).Count(row => row.Action == "shift.auto_closed");
        Assert.Equal(HttpStatusCode.OK, endResponse.StatusCode);
        Assert.Contains(status, new[] { "Ended", "AutoClosed" });
        Assert.Equal(status == "AutoClosed" ? 1 : 0, audits);
        Assert.Equal(status == "AutoClosed" ? 1 : 0, (await auto).Inactivity);
    }

    [Fact]
    public async Task Inactivity_BatchesRejectedForLowAccuracy_KeepTheShiftAlive()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-1), northM: 100)), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 1, _ct);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);

        api.Clock.Advance(TimeSpan.FromMinutes(50));
        var noisyAt = api.Clock.Now;
        var token = api.TokenFor(driving.Driver);
        await api.SendAsync(token, Batch(OnRoute(2, noisyAt.AddSeconds(-1), northM: 150) with { AccuracyM = 300 }), _ct);
        var signals = api.Services.GetRequiredService<ILiveSignals>();
        await EventuallyAsync(
            async () => (await signals.LastSeenAsync([driving.Shift.Id], _ct)).Value,
            seen => seen?.GetValueOrDefault(driving.Shift.Id) >= noisyAt,
            _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(15));
        var summary = await worker.AutoCloseAsync(driving.Fleet.TenantId, _ct);

        Assert.Equal(new(0, 0), summary);
        Assert.Equal("Active", (await StatusAsync(driving.Shift.Id)).Status);
        Assert.Equal(1, await database.CountPositionsAsync("bus_id = @id", driving.BusId, _ct));
    }

    [Fact]
    public async Task Inactivity_WhileTheHistoryWriterIsBehind_IsSkipped()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        await api.Services.GetRequiredService<ILiveSignals>().ReportHistoryBehindAsync(TimeSpan.FromMinutes(5), _ct);

        api.Clock.Advance(TimeSpan.FromMinutes(61));
        var summary = await worker.AutoCloseAsync(driving.Fleet.TenantId, _ct);

        Assert.Equal(new(0, 0, InactivitySkipped: true), summary);
        Assert.Equal("Active", (await StatusAsync(driving.Shift.Id)).Status);
    }

    [Fact]
    public async Task WithoutRedis_InactivityIsSkipped_ButTheDailyCutoffStillCloses()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var cut = BoliviaTime.NextOccurrence(api.Clock.Now, new TimeOnly(3, 0));
        var other = await api.StartDrivingAsync(client, _ct, fleet: driving.Fleet);
        await using var worker = database.CreateWorker(
            api.Clock,
            api.KeyPrefix,
            new Dictionary<string, string?> { ["ConnectionStrings:Redis"] = WorkerTestKit.UnreachableRedis() });

        api.Clock.Advance(cut - api.Clock.Now + TimeSpan.FromMinutes(61));
        var afterCut = await worker.AutoCloseAsync(driving.Fleet.TenantId, _ct);

        Assert.Equal(new(0, 2, InactivitySkipped: true), afterCut);
        Assert.Equal(("AutoClosed", cut), await StatusAsync(driving.Shift.Id));
        Assert.Equal(("AutoClosed", cut), await StatusAsync(other.Shift.Id));
    }

    [Fact]
    public async Task DailyCutoff_WithATripStartedAfterTheCut_EndsAtThatTrip()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var cut = BoliviaTime.NextOccurrence(api.Clock.Now, new TimeOnly(3, 0));
        await using var worker = database.CreateWorker(api.Clock, api.KeyPrefix);
        api.Clock.Advance(cut - api.Clock.Now + TimeSpan.FromMinutes(10));
        var switchedAt = api.Clock.Now;
        using var switched = await client.PostAsDriverAsync(
            $"/driver/shifts/{driving.Shift.Id}/trips/switch-direction", api.TokenFor(driving.Driver), new { direction = "Inbound" }, _ct);
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);

        api.Clock.Advance(TimeSpan.FromMinutes(5));
        var summary = await worker.AutoCloseAsync(driving.Fleet.TenantId, _ct);

        var trips = await database.AdminListAsync(
            "SELECT started_at, ended_at FROM trips WHERE shift_id = @id ORDER BY sequence",
            driving.Shift.Id,
            reader => (Started: reader.GetFieldValue<DateTimeOffset>(0), Ended: reader.GetFieldValue<DateTimeOffset>(1)),
            _ct);
        var (status, endedAt) = await StatusAsync(driving.Shift.Id);
        Assert.Equal(1, summary.DailyCutoff);
        Assert.Equal(("AutoClosed", switchedAt.ToUnixTimeMilliseconds()), (status, endedAt.ToUnixTimeMilliseconds()));
        Assert.Equal(2, trips.Count);
        Assert.Equal(switchedAt.ToUnixTimeMilliseconds(), trips[0].Ended.ToUnixTimeMilliseconds());
        Assert.Equal(endedAt, trips[1].Ended);
        Assert.All(trips, trip => Assert.True(trip.Started <= trip.Ended));
    }

    [Fact]
    public async Task WithTwoApiNodesAndTheBackplane_TheRelayedBusRemovedArrivesOnce()
    {
        var keyPrefix = RedisFixture.NewKeyPrefix();
        var settings = new Dictionary<string, string>
        {
            ["SignalR:UseRedisBackplane"] = "true",
            ["Redis:KeyPrefix"] = keyPrefix,
        };
        await using var nodeA = new IdentityApiFactory(database, settings: settings);
        await using var nodeB = new IdentityApiFactory(database, settings: settings);
        nodeB.Clock.Advance(nodeA.Clock.Now - nodeB.Clock.Now);
        using var client = nodeA.CreateApiClient();
        var driving = await nodeA.StartDrivingAsync(client, _ct);
        await using var passenger = await nodeB.StartReceiverAsync(_ct);
        await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        await nodeA.SendAsync(driving.Token, Batch(OnRoute(1, nodeA.Clock.Now.AddSeconds(-1), northM: 100)), _ct);
        await passenger.NextLineAsync();
        await using var worker = database.CreateWorker(nodeA.Clock, keyPrefix);
        await WaitForSubscribersAsync(nodeA, nodeB);

        nodeA.Clock.Advance(TimeSpan.FromMinutes(61));
        await worker.AutoCloseAsync(driving.Fleet.TenantId, _ct);

        var removed = await passenger.NextRemovedAsync();
        await Task.Delay(TimeSpan.FromSeconds(2), _ct);
        Assert.Equal(BusRemovedReason.ShiftEnded, removed.Reason);
        Assert.False(passenger.HasPendingRemoval);
    }

    private static async Task WaitForSubscribersAsync(params IdentityApiFactory[] nodes)
    {
        foreach (var node in nodes)
        {
            var subscriber = node.Services.GetRequiredService<LiveEventRelaySubscriber>();
            await EventuallyAsync(() => Task.FromResult(subscriber.IsSubscribed), subscribed => subscribed, CancellationToken.None, seconds: 10);
        }
    }

    private async Task<(string Status, DateTimeOffset EndedAt)> StatusAsync(Guid shiftId)
    {
        await using var command = database.Admin.CreateCommand("SELECT status, ended_at FROM shifts WHERE id = @id");
        command.Parameters.AddWithValue("id", shiftId);
        await using var reader = await command.ExecuteReaderAsync(_ct);
        await reader.ReadAsync(_ct);
        return (reader.GetString(0), reader.IsDBNull(1) ? default : reader.GetFieldValue<DateTimeOffset>(1));
    }
}
