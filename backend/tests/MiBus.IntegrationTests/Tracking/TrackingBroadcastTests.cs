using MiBus.Domain;
using Microsoft.AspNetCore.SignalR.Client;
using static MiBus.IntegrationTests.Tracking.PocData;

namespace MiBus.IntegrationTests.Tracking;

/// <summary>Difusión de <c>BusMoved</c> por grupos <c>line:{lineId}:{dir}</c>.</summary>
public sealed class TrackingBroadcastTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Receiver_OnSameLineAndDirection_ReceivesBusMoved()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);
        var recordedAt = DateTimeOffset.UtcNow.AddSeconds(-2);

        await SendAsync(client, Bus1Token, Batch(Position(1, recordedAt, lat: -17.40)), _ct);

        var moved = await receiver.NextAsync();
        Assert.Equal(Bus1, moved.BusId);
        Assert.Equal(Line105, moved.LineId);
        Assert.Equal(Direction.Outbound, moved.Direction);
        Assert.Equal(-17.40, moved.Lat);
        Assert.Equal(recordedAt, moved.RecordedAt);
    }

    [Fact]
    public async Task PositionWithoutSpeedAndHeading_IsBroadcastWithNulls()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);

        await SendAsync(client, Bus1Token, Batch(Position(1, DateTimeOffset.UtcNow.AddSeconds(-1), speedKmh: null, heading: null)), _ct);

        var moved = await receiver.NextAsync();
        Assert.Null(moved.SpeedKmh);
        Assert.Null(moved.Heading);
        var snapshot = await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);
        Assert.Null(Assert.Single(snapshot).Heading);
    }

    [Theory]
    [InlineData(201.0, 90.0, null, 90.0)]
    [InlineData(-1.0, 90.0, null, 90.0)]
    [InlineData(35.0, 360.0, 35.0, null)]
    public async Task Post_SpeedOrHeadingOutOfRange_Returns200AndBroadcastsFieldAsNull(
        double speedKmh, double heading, double? expectedSpeed, double? expectedHeading)
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);

        var result = await SendAsync(
            client, Bus1Token, Batch(Position(7, DateTimeOffset.UtcNow.AddSeconds(-1), speedKmh: speedKmh, heading: heading)), _ct);

        Assert.Equal(new(1, 0, 0, 7), result);
        var moved = await receiver.NextAsync();
        Assert.Equal(expectedSpeed, moved.SpeedKmh);
        Assert.Equal(expectedHeading, moved.Heading);
    }

    [Fact]
    public async Task Receivers_OnOtherDirectionOrOtherLine_DoNotReceive()
    {
        await using var api = new TrackingApiFactory(settings: OtherLineDeviceSettings);
        using var client = api.CreateClient();
        await using var inboundReceiver = await api.StartReceiverAsync(_ct);
        await using var otherLineReceiver = await api.StartReceiverAsync(_ct);
        await inboundReceiver.JoinLineAsync(Line105, Direction.Inbound, _ct);
        await otherLineReceiver.JoinLineAsync(OtherLine, Direction.Outbound, _ct);
        var now = DateTimeOffset.UtcNow;

        // bus 1 = línea 105 Outbound: ninguno de los dos receptores debe recibirlo.
        await SendAsync(client, Bus1Token, Batch(Position(1, now.AddSeconds(-3))), _ct);
        // Centinelas que sí deben llegar (después del evento de bus 1).
        await SendAsync(client, Bus2Token, Batch(Position(1, now.AddSeconds(-2))), _ct);
        await SendAsync(client, OtherLineToken, Batch(Position(1, now.AddSeconds(-1))), _ct);

        Assert.Equal(Bus2, (await inboundReceiver.NextAsync()).BusId);
        Assert.Equal(OtherLineBus, (await otherLineReceiver.NextAsync()).BusId);
        Assert.False(inboundReceiver.HasPending);
        Assert.False(otherLineReceiver.HasPending);
    }

    [Fact]
    public async Task JoinLine_ReturnsCurrentSnapshotOfLineAndDirection()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        var now = DateTimeOffset.UtcNow;
        await SendAsync(client, Bus1Token, Batch(Position(1, now.AddSeconds(-10)), Position(2, now.AddSeconds(-5), lat: -17.41)), _ct);
        await SendAsync(client, Bus2Token, Batch(Position(1, now.AddSeconds(-4))), _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);

        var outbound = await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);
        var inbound = await receiver.JoinLineAsync(Line105, Direction.Inbound, _ct);
        var otherLine = await receiver.JoinLineAsync(OtherLine, Direction.Outbound, _ct);

        var bus1 = Assert.Single(outbound);
        Assert.Equal(Bus1, bus1.BusId);
        Assert.Equal(-17.41, bus1.Lat);
        Assert.Equal(now.AddSeconds(-5), bus1.RecordedAt);
        Assert.Equal(Bus2, Assert.Single(inbound).BusId);
        Assert.Empty(otherLine);
    }

    [Fact]
    public async Task DuplicateSeq_IsNotBroadcastTwice()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);
        var now = DateTimeOffset.UtcNow;
        var batch = Batch(Position(1, now.AddSeconds(-10), lat: -17.1));

        await SendAsync(client, Bus1Token, batch, _ct);
        var resent = await SendAsync(client, Bus1Token, batch, _ct);
        await SendAsync(client, Bus1Token, batch with { Positions = [Position(2, now.AddSeconds(-5), lat: -17.2)] }, _ct);

        Assert.Equal(new(0, 1, 0, 1), resent);
        Assert.Equal(-17.1, (await receiver.NextAsync()).Lat);
        Assert.Equal(-17.2, (await receiver.NextAsync()).Lat);
        Assert.False(receiver.HasPending);
    }

    [Fact]
    public async Task PositionOlderThanLastKnown_IsNotBroadcast()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);
        var now = DateTimeOffset.UtcNow;

        await SendAsync(client, Bus1Token, Batch(Position(10, now.AddSeconds(-10), lat: -17.1)), _ct);
        var late = await SendAsync(client, Bus1Token, Batch(Position(5, now.AddSeconds(-60), lat: -17.9)), _ct);
        await SendAsync(client, Bus1Token, Batch(Position(11, now.AddSeconds(-5), lat: -17.2)), _ct);

        Assert.Equal(new(1, 0, 0, 5), late);
        Assert.Equal(-17.1, (await receiver.NextAsync()).Lat);
        Assert.Equal(-17.2, (await receiver.NextAsync()).Lat);
        Assert.False(receiver.HasPending);
    }

    [Fact]
    public async Task LeaveLine_StopsEvents()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);
        await receiver.JoinLineAsync(Line105, Direction.Inbound, _ct);
        var now = DateTimeOffset.UtcNow;

        await receiver.Connection.InvokeAsync("LeaveLine", Line105, Direction.Outbound, _ct);
        await SendAsync(client, Bus1Token, Batch(Position(1, now.AddSeconds(-2))), _ct);
        await SendAsync(client, Bus2Token, Batch(Position(1, now.AddSeconds(-1))), _ct);

        Assert.Equal(Bus2, (await receiver.NextAsync()).BusId);
        Assert.False(receiver.HasPending);
    }

    /// <summary>
    /// Los grupos de SignalR son de la conexión, no del cliente: al reconectar (conexión nueva) el cliente
    /// no recibe nada hasta volver a llamar <c>JoinLine</c>. Por eso la app debe llamarlo en cada reconexión.
    /// </summary>
    [Fact]
    public async Task AfterReconnect_WithoutJoinLine_NoEventsAreReceived()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);
        var firstConnectionId = receiver.Connection.ConnectionId;

        await receiver.Connection.StopAsync(_ct);
        await receiver.Connection.StartAsync(_ct);
        Assert.NotEqual(firstConnectionId, receiver.Connection.ConnectionId);

        // Centinela en otro grupo, unido después de reconectar.
        await receiver.JoinLineAsync(Line105, Direction.Inbound, _ct);
        var now = DateTimeOffset.UtcNow;
        await SendAsync(client, Bus1Token, Batch(Position(1, now.AddSeconds(-2))), _ct);
        await SendAsync(client, Bus2Token, Batch(Position(1, now.AddSeconds(-1))), _ct);

        Assert.Equal(Bus2, (await receiver.NextAsync()).BusId);
        Assert.False(receiver.HasPending);
    }

    [Fact]
    public async Task JoinLine_InvalidDirection_Fails()
    {
        await using var api = new TrackingApiFactory();
        await using var receiver = await api.StartReceiverAsync(_ct);

        await Assert.ThrowsAsync<Microsoft.AspNetCore.SignalR.HubException>(() =>
            receiver.Connection.InvokeAsync<object>("JoinLine", Line105, 7, _ct));
    }
}
