using MiBus.Domain;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using static MiBus.IntegrationTests.Live.LiveTestKit;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Live;

public sealed class BackplaneTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithTheRedisBackplane_APassengerOnAnotherNodeReceivesTheBus()
    {
        var settings = new Dictionary<string, string>
        {
            ["SignalR:UseRedisBackplane"] = "true",
            ["Redis:KeyPrefix"] = RedisFixture.NewKeyPrefix(),
        };
        await using var nodeA = new IdentityApiFactory(database, settings: settings);
        await using var nodeB = new IdentityApiFactory(database, settings: settings);
        using var client = nodeA.CreateApiClient();
        var driving = await nodeA.StartDrivingAsync(client, _ct);
        await using var passenger = await nodeB.StartReceiverAsync(_ct);
        await passenger.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);

        await nodeA.SendAsync(driving.Token, Batch(OnRoute(1, nodeA.Clock.Now.AddSeconds(-1), northM: 800)), _ct);

        var moved = await passenger.NextLineAsync();
        Assert.Equal(driving.BusId, moved.BusId);
        Assert.NotNull(moved.ProgressM);
    }
}
