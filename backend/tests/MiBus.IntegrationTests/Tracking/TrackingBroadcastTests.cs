using MiBus.Domain;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Microsoft.AspNetCore.SignalR.Client;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Tracking;

public sealed class TrackingBroadcastTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Receiver_OnSameLineAndDirection_ReceivesBusMoved()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        var recordedAt = api.Clock.Now.AddSeconds(-2);

        await api.SendAsync(driving.Token, Batch(Position(1, recordedAt, lat: -17.40)), _ct);

        var moved = await receiver.NextAsync();
        Assert.Equal(driving.BusId, moved.BusId);
        Assert.Equal(driving.Fleet.LineId, moved.LineId);
        Assert.Equal(Direction.Outbound, moved.Direction);
        Assert.Equal(-17.40, moved.Lat);
        Assert.Equal(recordedAt, moved.RecordedAt);
    }

    [Fact]
    public async Task PositionWithoutSpeedAndHeading_IsBroadcastWithNulls()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);

        await api.SendAsync(driving.Token, Batch(Position(1, api.Clock.Now.AddSeconds(-1), speedKmh: null, heading: null)), _ct);

        var moved = await receiver.NextAsync();
        Assert.Null(moved.SpeedKmh);
        Assert.Null(moved.Heading);
        var snapshot = await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        Assert.Null(Assert.Single(snapshot).Heading);
    }

    [Theory]
    [InlineData(201.0, 90.0, null, 90.0)]
    [InlineData(-1.0, 90.0, null, 90.0)]
    [InlineData(35.0, 360.0, 35.0, null)]
    public async Task SpeedOrHeadingOutOfRange_IsAcceptedAndBroadcastsFieldAsNull(
        double speedKmh, double heading, double? expectedSpeed, double? expectedHeading)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);

        var result = await api.SendAsync(
            driving.Token, Batch(Position(7, api.Clock.Now.AddSeconds(-1), speedKmh: speedKmh, heading: heading)), _ct);

        Assert.Equal(new(1, 0, 0, 7), result with { Neighbors = null, Progress = null });
        var moved = await receiver.NextAsync();
        Assert.Equal(expectedSpeed, moved.SpeedKmh);
        Assert.Equal(expectedHeading, moved.Heading);
    }

    [Fact]
    public async Task Receivers_OnOtherDirectionOrOtherLine_DoNotReceive()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var outbound = await api.StartDrivingAsync(client, _ct);
        var inbound = await api.StartDrivingAsync(client, _ct, Direction.Inbound, outbound.Fleet);
        var otherLine = await api.StartDrivingAsync(client, _ct);
        await using var inboundReceiver = await api.StartReceiverAsync(_ct);
        await using var otherLineReceiver = await api.StartReceiverAsync(_ct);
        await inboundReceiver.JoinLineAsync(outbound.Fleet.LineId, Direction.Inbound, _ct);
        await otherLineReceiver.JoinLineAsync(otherLine.Fleet.LineId, Direction.Outbound, _ct);
        var now = api.Clock.Now;

        await api.SendAsync(outbound.Token, Batch(Position(1, now.AddSeconds(-3))), _ct);
        await api.SendAsync(inbound.Token, Batch(Position(1, now.AddSeconds(-2))), _ct);
        await api.SendAsync(otherLine.Token, Batch(Position(1, now.AddSeconds(-1))), _ct);

        Assert.Equal(inbound.BusId, (await inboundReceiver.NextAsync()).BusId);
        Assert.Equal(otherLine.BusId, (await otherLineReceiver.NextAsync()).BusId);
        Assert.False(inboundReceiver.HasPending);
        Assert.False(otherLineReceiver.HasPending);
    }

    [Fact]
    public async Task JoinLine_ReturnsCurrentSnapshotOfLineAndDirection()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var outbound = await api.StartDrivingAsync(client, _ct);
        var inbound = await api.StartDrivingAsync(client, _ct, Direction.Inbound, outbound.Fleet);
        var otherFleet = await database.CreateFleetAsync(_ct);
        api.Clock.Advance(TimeSpan.FromSeconds(30));
        var now = api.Clock.Now;
        await api.SendAsync(outbound.Token, Batch(Position(1, now.AddSeconds(-10)), Position(2, now.AddSeconds(-5), lat: -17.41)), _ct);
        await api.SendAsync(inbound.Token, Batch(Position(1, now.AddSeconds(-4))), _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);

        var outboundSnapshot = await receiver.JoinLineAsync(outbound.Fleet.LineId, Direction.Outbound, _ct);
        var inboundSnapshot = await receiver.JoinLineAsync(outbound.Fleet.LineId, Direction.Inbound, _ct);
        var otherLineSnapshot = await receiver.JoinLineAsync(otherFleet.LineId, Direction.Outbound, _ct);

        var bus = Assert.Single(outboundSnapshot);
        Assert.Equal(outbound.BusId, bus.BusId);
        Assert.Equal(-17.41, bus.Lat);
        Assert.Equal(now.AddSeconds(-5).ToUnixTimeMilliseconds(), bus.RecordedAt.ToUnixTimeMilliseconds());
        Assert.Equal(inbound.BusId, Assert.Single(inboundSnapshot).BusId);
        Assert.Empty(otherLineSnapshot);
    }

    [Fact]
    public async Task DuplicateSeq_IsNotBroadcastTwice()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        api.Clock.Advance(TimeSpan.FromSeconds(30));
        var now = api.Clock.Now;
        var batch = Batch(Position(1, now.AddSeconds(-10), lat: -17.1));

        await api.SendAsync(driving.Token, batch, _ct);
        var resent = await api.SendAsync(driving.Token, batch, _ct);
        await api.SendAsync(driving.Token, batch with { Positions = [Position(2, now.AddSeconds(-5), lat: -17.2)] }, _ct);

        Assert.Equal(new(0, 1, 0, 1), resent with { Neighbors = null, Progress = null });
        Assert.Equal(-17.1, (await receiver.NextAsync()).Lat);
        Assert.Equal(-17.2, (await receiver.NextAsync()).Lat);
        Assert.False(receiver.HasPending);
    }

    [Fact]
    public async Task PositionOlderThanLastKnown_IsNotBroadcast()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        api.Clock.Advance(TimeSpan.FromMinutes(2));
        var now = api.Clock.Now;

        await api.SendAsync(driving.Token, Batch(Position(10, now.AddSeconds(-10), lat: -17.1)), _ct);
        var late = await api.SendAsync(driving.Token, Batch(Position(5, now.AddSeconds(-60), lat: -17.9)), _ct);
        await api.SendAsync(driving.Token, Batch(Position(11, now.AddSeconds(-5), lat: -17.2)), _ct);

        Assert.Equal(new(1, 0, 0, 5), late with { Neighbors = null, Progress = null });
        Assert.Equal(-17.1, (await receiver.NextAsync()).Lat);
        Assert.Equal(-17.2, (await receiver.NextAsync()).Lat);
        Assert.False(receiver.HasPending);
    }

    [Fact]
    public async Task LeaveLine_StopsEvents()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var outbound = await api.StartDrivingAsync(client, _ct);
        var inbound = await api.StartDrivingAsync(client, _ct, Direction.Inbound, outbound.Fleet);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(outbound.Fleet.LineId, Direction.Outbound, _ct);
        await receiver.JoinLineAsync(outbound.Fleet.LineId, Direction.Inbound, _ct);
        var now = api.Clock.Now;

        await receiver.Connection.InvokeAsync("LeaveLine", outbound.Fleet.LineId, Direction.Outbound, _ct);
        await api.SendAsync(outbound.Token, Batch(Position(1, now.AddSeconds(-2))), _ct);
        await api.SendAsync(inbound.Token, Batch(Position(1, now.AddSeconds(-1))), _ct);

        Assert.Equal(inbound.BusId, (await receiver.NextAsync()).BusId);
        Assert.False(receiver.HasPending);
    }

    [Fact]
    public async Task AfterReconnect_WithoutJoinLine_NoEventsAreReceived()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var outbound = await api.StartDrivingAsync(client, _ct);
        var inbound = await api.StartDrivingAsync(client, _ct, Direction.Inbound, outbound.Fleet);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(outbound.Fleet.LineId, Direction.Outbound, _ct);
        var firstConnectionId = receiver.Connection.ConnectionId;

        await receiver.Connection.StopAsync(_ct);
        await receiver.Connection.StartAsync(_ct);
        Assert.NotEqual(firstConnectionId, receiver.Connection.ConnectionId);

        await receiver.JoinLineAsync(outbound.Fleet.LineId, Direction.Inbound, _ct);
        var now = api.Clock.Now;
        await api.SendAsync(outbound.Token, Batch(Position(1, now.AddSeconds(-2))), _ct);
        await api.SendAsync(inbound.Token, Batch(Position(1, now.AddSeconds(-1))), _ct);

        Assert.Equal(inbound.BusId, (await receiver.NextAsync()).BusId);
        Assert.False(receiver.HasPending);
    }

    [Fact]
    public async Task JoinLine_InvalidDirection_Fails()
    {
        await using var api = new IdentityApiFactory(database);
        await using var receiver = await api.StartReceiverAsync(_ct);

        await Assert.ThrowsAsync<Microsoft.AspNetCore.SignalR.HubException>(() =>
            receiver.Connection.InvokeAsync<object>("JoinLine", Guid.NewGuid(), 7, _ct));
    }
}
