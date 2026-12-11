using System.Net;
using MiBus.Application.Shifts;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Live;

public sealed class OccupancyTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReportOccupancy_SavesTheReport_BroadcastsIt_AndAppearsInTheShift()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var passenger = await api.StartReceiverAsync(_ct);
        await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        await api.SendAsync(driving.Token, Batch(OnRoute(1, api.Clock.Now.AddSeconds(-1), northM: 400)), _ct);
        await passenger.NextLineAsync();

        using var reported = await client.PutAsDriverAsync($"/driver/shifts/{driving.Shift.Id}/occupancy", driving.Token, new { level = "Seats" }, _ct);
        var moved = await passenger.NextLineAsync();
        using var shiftResponse = await client.GetWithAsync($"/driver/shifts/{driving.Shift.Id}", _ct, bearer: driving.Token);
        var shift = await shiftResponse.ExpectAsync<DriverShiftResponse>(HttpStatusCode.OK, _ct);

        Assert.Equal(HttpStatusCode.NoContent, reported.StatusCode);
        Assert.Equal(OccupancyLevel.Seats, moved.Occupancy);
        Assert.Equal(OccupancyLevel.Seats, shift.Occupancy!.Level);
        Assert.Equal(1, await CountReportsAsync(driving.Shift.Id));
        var snapshot = await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        Assert.Equal(OccupancyLevel.Seats, Assert.Single(snapshot).Occupancy);
    }

    [Fact]
    public async Task ReportOccupancy_SameLevelWithinTenSeconds_DoesNotAddARow()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var path = $"/driver/shifts/{driving.Shift.Id}/occupancy";

        using var first = await client.PutAsDriverAsync(path, driving.Token, new { level = "Full" }, _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(5));
        using var repeated = await client.PutAsDriverAsync(path, driving.Token, new { level = "Full" }, _ct);
        using var changed = await client.PutAsDriverAsync(path, driving.Token, new { level = "Empty" }, _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(11));
        using var later = await client.PutAsDriverAsync(path, driving.Token, new { level = "Empty" }, _ct);

        Assert.All(new[] { first, repeated, changed, later }, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        Assert.Equal(3, await CountReportsAsync(driving.Shift.Id));
    }

    [Fact]
    public async Task ReportOccupancy_ClosedShift_OtherDriversShift_OrInvalidLevel_IsRejected()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var other = await api.StartDrivingAsync(client, _ct, fleet: driving.Fleet);
        var path = $"/driver/shifts/{driving.Shift.Id}/occupancy";

        using var invalid = await client.PutAsDriverAsync(path, driving.Token, new { level = "Medio" }, _ct);
        using var invalidNumber = await client.PutAsDriverAsync(path, driving.Token, new { level = 7 }, _ct);
        using var foreign = await client.PutAsDriverAsync(path, other.Token, new { level = "Full" }, _ct);
        using var ended = await client.PostAsDriverAsync($"/driver/shifts/{driving.Shift.Id}/end", driving.Token, null, _ct);
        using var closed = await client.PutAsDriverAsync(path, driving.Token, new { level = "Full" }, _ct);

        Assert.Equal(HttpStatusCode.OK, ended.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidNumber.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        var problem = await closed.ExpectProblemAsync(HttpStatusCode.Conflict, _ct);
        Assert.Equal("shift-closed", problem.GetProperty("type").GetString());
        Assert.Equal(0, await CountReportsAsync(driving.Shift.Id));
    }

    private async Task<long> CountReportsAsync(Guid shiftId) =>
        await database.AdminScalarAsync<long>("SELECT count(*) FROM occupancy_reports WHERE shift_id = @id", shiftId, _ct);
}
