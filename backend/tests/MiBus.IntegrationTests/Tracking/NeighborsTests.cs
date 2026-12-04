using System.Text.Json;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Tracking;

public sealed class NeighborsTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheConfirmationAndTheAssignment_IncludeTheBusesAheadAndBehind()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fleet = await database.CreateFleetAsync(_ct);
        var lead = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var follower = await api.StartDrivingAsync(client, _ct, fleet: fleet);
        var now = api.Clock.Now;

        var alone = await api.SendAsync(lead.Token, Batch(OnRoute(1, now.AddSeconds(-3), northM: 900)), _ct);
        var behindLead = await api.SendAsync(follower.Token, Batch(OnRoute(1, now.AddSeconds(-2), northM: 300)), _ct);
        var cached = await api.SendAsync(lead.Token, Batch(OnRoute(2, now.AddSeconds(-1), northM: 910)), _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(11));
        var refreshed = await api.SendAsync(lead.Token, Batch(OnRoute(3, api.Clock.Now.AddSeconds(-1), northM: 920)), _ct);
        using var assignmentResponse = await client.GetWithAsync("/driver/me/assignment", _ct, bearer: follower.Token);
        using var assignment = JsonDocument.Parse(await assignmentResponse.Content.ReadAsStringAsync(_ct));

        Assert.NotNull(alone.Neighbors);
        Assert.Equal((null, null), (alone.Neighbors.Ahead, alone.Neighbors.Behind));
        Assert.Null(behindLead.Neighbors!.Behind);
        Assert.Equal(lead.BusId, behindLead.Neighbors.Ahead!.BusId);
        Assert.InRange(behindLead.Neighbors.Ahead.GapM, 570, 630);
        Assert.True(behindLead.Neighbors.Ahead.GapMinutes >= 1);
        Assert.Null(cached.Neighbors!.Behind);
        Assert.Equal(follower.BusId, refreshed.Neighbors!.Behind!.BusId);
        Assert.Null(refreshed.Neighbors.Ahead);
        var neighbors = assignment.RootElement.GetProperty("neighbors");
        Assert.Equal(lead.BusId, neighbors.GetProperty("ahead").GetProperty("busId").GetGuid());
        Assert.Equal(JsonValueKind.Null, neighbors.GetProperty("behind").ValueKind);
        Assert.True(neighbors.GetProperty("ahead").GetProperty("gapM").GetInt32() > 500);
    }

    [Fact]
    public async Task TheAssignment_WithoutLivePosition_HasNoNeighbors()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);

        using var response = await client.GetWithAsync("/driver/me/assignment", _ct, bearer: driving.Token);
        using var assignment = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));

        Assert.Equal(JsonValueKind.Null, assignment.RootElement.GetProperty("neighbors").ValueKind);
    }
}
