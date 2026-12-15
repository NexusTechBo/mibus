using System.Globalization;
using System.Net;
using MiBus.Application.Shifts;
using MiBus.Infrastructure.Tracking.History;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using MiBus.IntegrationTests.Worker;
using Npgsql;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Shifts;

public sealed class ShiftTrackTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheShiftTrack_FollowsThePositionsInOrder_AndSimplifiesWithTheTolerance()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var start = api.Clock.Now;
        var positions = Enumerable.Range(0, 31)
            .Select(i => OnRoute(i + 1, start.AddSeconds(5 * i), northM: 50 * i, eastM: i % 2 == 0 ? 0 : 8))
            .ToArray();
        api.Clock.Advance(TimeSpan.FromSeconds(160));
        await api.SendAsync(driving.Token, Batch(positions), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 31, _ct);
        var operatorUser = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantOperator", _ct);

        var raw = await TrackAsync(client, operatorUser, $"/admin/shifts/{driving.Shift.Id}/track?simplifyM=0");
        var byDefault = await TrackAsync(client, operatorUser, $"/admin/shifts/{driving.Shift.Id}/track");
        var simplified = await TrackAsync(client, operatorUser, $"/admin/shifts/{driving.Shift.Id}/track?simplifyM=20");

        Assert.Equal((driving.Shift.Id, (Guid?)null, 31), (raw.ShiftId, raw.TripId, raw.PointCount));
        Assert.Equal(31, raw.Geometry!.Coordinates.Count);
        Assert.Equal(Math.Round(positions[0].Lng, 6), raw.Geometry.Coordinates[0][0], 6);
        Assert.Equal(Math.Round(positions[0].Lat, 6), raw.Geometry.Coordinates[0][1], 6);
        Assert.Equal(Math.Round(positions[^1].Lat, 6), raw.Geometry.Coordinates[^1][1], 6);
        Assert.Equal(31, byDefault.Geometry!.Coordinates.Count);
        Assert.Equal(31, simplified.PointCount);
        Assert.Equal(2, simplified.Geometry!.Coordinates.Count);
        Assert.Equal(driving.Shift.StartedAt - ShiftTrackService.WindowMargin, raw.From);
        Assert.Equal(api.Clock.Now + ShiftTrackService.WindowMargin, raw.To);
    }

    [Fact]
    public async Task TheTrack_CanBeFilteredByTripAndSince()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var other = await api.StartDrivingAsync(client, _ct, fleet: driving.Fleet);
        var start = api.Clock.Now;
        var outbound = Enumerable.Range(0, 10).Select(i => OnRoute(i + 1, start.AddSeconds(5 * i), northM: 50 * i)).ToArray();
        api.Clock.Advance(TimeSpan.FromSeconds(55));
        await api.SendAsync(driving.Token, Batch(outbound), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 10, _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(5));
        using (var switched = await client.PostAsDriverAsync(
            $"/driver/shifts/{driving.Shift.Id}/trips/switch-direction", driving.Token, new { direction = "Inbound" }, _ct))
        {
            Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        }

        var inboundStart = api.Clock.Now.AddSeconds(1);
        var inbound = Enumerable.Range(0, 6).Select(i => OnRoute(100 + i, inboundStart.AddSeconds(5 * i), northM: 450 - (50 * i))).ToArray();
        api.Clock.Advance(TimeSpan.FromSeconds(40));
        await api.SendAsync(driving.Token, Batch(inbound), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", driving.BusId, 16, _ct);
        var operatorUser = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantOperator", _ct);
        using var detailResponse = await client.GetAsAsync($"/admin/shifts/{driving.Shift.Id}", operatorUser, _ct);
        var trips = (await detailResponse.ExpectAsync<ShiftDetailResponse>(HttpStatusCode.OK, _ct)).Trips.OrderBy(t => t.Sequence).ToList();
        var since = Uri.EscapeDataString(start.AddSeconds(23).ToString("O", CultureInfo.InvariantCulture));

        var whole = await TrackAsync(client, operatorUser, $"/admin/shifts/{driving.Shift.Id}/track");
        var first = await TrackAsync(client, operatorUser, $"/admin/shifts/{driving.Shift.Id}/track?tripId={trips[0].Id}&simplifyM=0");
        var second = await TrackAsync(client, operatorUser, $"/admin/shifts/{driving.Shift.Id}/track?tripId={trips[1].Id}&simplifyM=0");
        var recent = await TrackAsync(client, operatorUser, $"/admin/shifts/{driving.Shift.Id}/track?since={since}&simplifyM=0");
        using var foreignTrip = await client.GetAsAsync(
            $"/admin/shifts/{driving.Shift.Id}/track?tripId={other.Shift.CurrentTrip!.Id}", operatorUser, _ct);

        Assert.Equal(2, trips.Count);
        Assert.Equal(16, whole.PointCount);
        Assert.Equal((trips[0].Id, 10, 10), (first.TripId!.Value, first.PointCount, first.Geometry!.Coordinates.Count));
        Assert.Equal((trips[1].Id, 6, 6), (second.TripId!.Value, second.PointCount, second.Geometry!.Coordinates.Count));
        Assert.Equal(Math.Round(inbound[0].Lat, 6), second.Geometry.Coordinates[0][1], 6);
        Assert.Equal(11, recent.PointCount);
        Assert.Equal(start.AddSeconds(23), recent.From);
        Assert.Equal(HttpStatusCode.NotFound, foreignTrip.StatusCode);
    }

    [Fact]
    public async Task WithoutTwoDistinctPositions_TheGeometryIsNull()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var empty = await api.StartDrivingAsync(client, _ct);
        var single = await api.StartDrivingAsync(client, _ct, fleet: empty.Fleet);
        var stopped = await api.StartDrivingAsync(client, _ct, fleet: empty.Fleet);
        var start = api.Clock.Now;
        api.Clock.Advance(TimeSpan.FromSeconds(30));
        await api.SendAsync(single.Token, Batch(OnRoute(1, start.AddSeconds(5), northM: 100)), _ct);
        await api.SendAsync(stopped.Token, Batch(OnRoute(1, start.AddSeconds(5), northM: 100), OnRoute(2, start.AddSeconds(10), northM: 100)), _ct);
        await database.WaitForPositionsAsync("bus_id = @id", single.BusId, 1, _ct);
        await database.WaitForPositionsAsync("bus_id = @id", stopped.BusId, 2, _ct);
        var operatorUser = await api.SignInAsAsync(client, empty.Fleet.TenantId, "TenantOperator", _ct);

        var none = await TrackAsync(client, operatorUser, $"/admin/shifts/{empty.Shift.Id}/track");
        var one = await TrackAsync(client, operatorUser, $"/admin/shifts/{single.Shift.Id}/track");
        var still = await TrackAsync(client, operatorUser, $"/admin/shifts/{stopped.Shift.Id}/track");

        Assert.Equal((0, true), (none.PointCount, none.Geometry is null));
        Assert.Equal((1, true), (one.PointCount, one.Geometry is null));
        Assert.Equal((2, true), (still.PointCount, still.Geometry is null));
    }

    [Fact]
    public async Task AnotherCentralsShift_AnUnknownShiftOrAnInvalidTolerance_AreRejected()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var otherFleet = await database.CreateFleetAsync(_ct);
        var foreignOperator = await api.SignInAsAsync(client, otherFleet.TenantId, "TenantOperator", _ct);
        var operatorUser = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantOperator", _ct);

        using var foreign = await client.GetAsAsync($"/admin/shifts/{driving.Shift.Id}/track", foreignOperator, _ct);
        using var unknown = await client.GetAsAsync($"/admin/shifts/{Guid.NewGuid()}/track", operatorUser, _ct);
        using var tooCoarse = await client.GetAsAsync($"/admin/shifts/{driving.Shift.Id}/track?simplifyM=80", operatorUser, _ct);
        using var negative = await client.GetAsAsync($"/admin/shifts/{driving.Shift.Id}/track?simplifyM=-1", operatorUser, _ct);

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.True((await tooCoarse.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("simplifyM", out _));
        Assert.True((await negative.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("simplifyM", out _));
    }

    [Fact]
    public async Task SinceWithoutOffset_IsRejected_AndSinceAfterTheWindow_ReturnsAnEmptyWindowAtItsEnd()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var operatorUser = await api.SignInAsAsync(client, driving.Fleet.TenantId, "TenantOperator", _ct);
        var local = api.Clock.Now.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        var later = Uri.EscapeDataString(api.Clock.Now.AddHours(2).ToOffset(TimeSpan.FromHours(-4)).ToString("O", CultureInfo.InvariantCulture));

        using var withoutOffset = await client.GetAsAsync($"/admin/shifts/{driving.Shift.Id}/track?since={local}", operatorUser, _ct);
        var afterWindow = await TrackAsync(client, operatorUser, $"/admin/shifts/{driving.Shift.Id}/track?since={later}");
        var utc = await TrackAsync(client, operatorUser, $"/admin/shifts/{driving.Shift.Id}/track?since={local}Z");

        Assert.True((await withoutOffset.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("since", out _));
        Assert.Equal(api.Clock.Now + ShiftTrackService.WindowMargin, afterWindow.To);
        Assert.Equal((afterWindow.To, 0, true), (afterWindow.From, afterWindow.PointCount, afterWindow.Geometry is null));
        Assert.Equal(0, utc.PointCount);
    }

    [Theory]
    [InlineData(false, "shift_id_recorded_at_idx")]
    [InlineData(true, "trip_id_recorded_at_idx")]
    public async Task TheTrackQueries_UnderRls_UseTheIndexAndPrunePartitions(bool byTrip, string index)
    {
        var tenant = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var otherMonths = new[] { -2, 1, 2 }
            .Select(i => "positions_p" + new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(i).ToString("yyyy_MM", CultureInfo.InvariantCulture))
            .ToList();
        var sql = (byTrip ? PositionHistoryQueries.TripTrackSql : PositionHistoryQueries.ShiftTrackSql)
            .Replace("@tolerance", "5", StringComparison.Ordinal)
            .Replace("@shift_id", $"'{Guid.NewGuid()}'::uuid", StringComparison.Ordinal)
            .Replace("@trip_id", $"'{Guid.NewGuid()}'::uuid", StringComparison.Ordinal)
            .Replace("@from", $"'{now.AddHours(-8):O}'::timestamptz", StringComparison.Ordinal)
            .Replace("@to", $"'{now:O}'::timestamptz", StringComparison.Ordinal);
        await using var connection = await database.OpenAppConnectionAsync(tenant, _ct);
        await using (var noSeqScan = new NpgsqlCommand("SET enable_seqscan = off", connection))
        {
            await noSeqScan.ExecuteNonQueryAsync(_ct);
        }

        await using var explain = new NpgsqlCommand("EXPLAIN (COSTS OFF) " + sql, connection);
        var plan = new List<string>();
        await using (var reader = await explain.ExecuteReaderAsync(_ct))
        {
            while (await reader.ReadAsync(_ct))
            {
                plan.Add(reader.GetString(0));
            }
        }

        var text = string.Join('\n', plan);
        Assert.Contains(index, text, StringComparison.Ordinal);
        Assert.DoesNotContain("Seq Scan", text, StringComparison.Ordinal);
        Assert.All(otherMonths, partition => Assert.DoesNotContain(partition, text, StringComparison.Ordinal));
    }

    private async Task<ShiftTrackResponse> TrackAsync(HttpClient client, SignedInUser user, string path)
    {
        using var response = await client.GetAsAsync(path, user, _ct);
        return await response.ExpectAsync<ShiftTrackResponse>(HttpStatusCode.OK, _ct);
    }
}
