using MiBus.Api.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class LineBroadcastThrottleTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);

    private readonly ManualTimeProvider _time = new(Now);

    [Fact]
    public void FirstPositionOfABus_IsSent()
    {
        var throttle = Create();

        Assert.True(throttle.ShouldSendToLine(Moved(0)));
        Assert.True(throttle.ShouldSendToLine(Moved(0, busId: Guid.NewGuid())));
    }

    [Fact]
    public void PositionsWithinTheInterval_AreDropped_AndTheNextOneAfterItIsSent()
    {
        var throttle = Create();

        var sent = new[] { 0, 5, 10, 15, 20, 25, 30 }.Select(seconds => throttle.ShouldSendToLine(Moved(seconds))).ToList();

        Assert.Equal([true, false, true, false, true, false, true], sent);
    }

    [Fact]
    public void AFiveSecondCadenceWithJitter_StillSendsEveryTenSeconds()
    {
        var throttle = Create();

        var sent = new[] { 0.0, 4.98, 9.97, 14.99, 19.96 }.Select(seconds => throttle.ShouldSendToLine(Moved(seconds))).ToList();

        Assert.Equal([true, false, true, false, true], sent);
    }

    [Fact]
    public void AnOccupancyChange_IsSentImmediately()
    {
        var throttle = Create();
        Assert.True(throttle.ShouldSendToLine(Moved(0, occupancy: OccupancyLevel.Seats)));

        Assert.True(throttle.ShouldSendToLine(Moved(0, occupancy: OccupancyLevel.Full)));
        Assert.True(throttle.ShouldSendToLine(Moved(2, occupancy: null)));
        Assert.False(throttle.ShouldSendToLine(Moved(4, occupancy: null)));
    }

    [Fact]
    public void TheFirstPositionAfterADirectionChange_IsSentImmediately()
    {
        var throttle = Create();
        Assert.True(throttle.ShouldSendToLine(Moved(0)));

        Assert.True(throttle.ShouldSendToLine(Moved(3, direction: Direction.Inbound)));
        Assert.False(throttle.ShouldSendToLine(Moved(6, direction: Direction.Inbound)));
    }

    [Fact]
    public void AfterBusRemoved_TheNextPositionInThatGroupIsSent()
    {
        var throttle = Create();
        Assert.True(throttle.ShouldSendToLine(Moved(0)));

        throttle.Forget(new BusRemoved(BusId, LineId, Direction.Inbound, BusRemovedReason.DirectionChanged));
        Assert.False(throttle.ShouldSendToLine(Moved(2)));
        throttle.Forget(new BusRemoved(BusId, LineId, Direction.Outbound, BusRemovedReason.ShiftEnded));

        Assert.True(throttle.ShouldSendToLine(Moved(4)));
    }

    [Fact]
    public void WithZeroInterval_EverythingIsSentAndNothingIsKept()
    {
        var throttle = Create(TimeSpan.Zero);

        Assert.All(Enumerable.Range(0, 5), second => Assert.True(throttle.ShouldSendToLine(Moved(second))));
        Assert.False(throttle.IsEnabled);
        Assert.Equal(0, throttle.Count);
    }

    [Fact]
    public void EntriesNotTouchedForTenMinutes_ArePurged()
    {
        var throttle = Create();
        throttle.ShouldSendToLine(Moved(0));
        throttle.ShouldSendToLine(Moved(0, busId: Guid.NewGuid()));
        Assert.Equal(2, throttle.Count);

        _time.Now = Now + LineBroadcastThrottle.EntryLifetime + TimeSpan.FromMinutes(1);
        throttle.ShouldSendToLine(Moved(700));

        Assert.Equal(1, throttle.Count);
    }

    [Fact]
    public void PastTheEntryCap_ANewBusIsSentWithoutLimit_AndKnownBusesKeepTheirLimit()
    {
        var throttle = Create();
        for (var index = 0; index < LineBroadcastThrottle.MaxEntries - 1; index++)
        {
            Assert.True(throttle.ShouldSendToLine(Moved(0, busId: Guid.NewGuid())));
        }

        Assert.True(throttle.ShouldSendToLine(Moved(0)));
        Assert.Equal(LineBroadcastThrottle.MaxEntries, throttle.Count);
        var overflow = Guid.NewGuid();

        var sent = new[] { 0, 2, 4 }.Select(seconds => throttle.ShouldSendToLine(Moved(seconds, busId: overflow))).ToList();

        Assert.Equal([true, true, true], sent);
        Assert.False(throttle.ShouldSendToLine(Moved(5)));
        Assert.Equal(LineBroadcastThrottle.MaxEntries, throttle.Count);
    }

    [Fact]
    public void APurgedBusIsSentAgain_AndTheEntriesStartOver()
    {
        var throttle = Create();
        Assert.True(throttle.ShouldSendToLine(Moved(0)));

        _time.Now = Now + LineBroadcastThrottle.EntryLifetime + TimeSpan.FromMinutes(1);

        Assert.True(throttle.ShouldSendToLine(Moved(3)));
        Assert.False(throttle.ShouldSendToLine(Moved(6)));
        Assert.Equal(1, throttle.Count);
    }

    [Fact]
    public async Task Notifier_SendsEveryBusMovedToTheCentral_AndLimitsOnlyTheLineGroup()
    {
        var clients = new RecordingHubClients();
        var notifier = new SignalRLiveBusNotifier(new RecordingHubContext(clients), Create(), NullLogger<SignalRLiveBusNotifier>.Instance);
        var line = TrackingGroups.Line(LineId, Direction.Outbound);
        var tenant = TrackingGroups.Tenant(TenantId);

        foreach (var seconds in new[] { 0, 5, 10 })
        {
            await notifier.BusMovedAsync(TenantId, Moved(seconds));
        }

        Assert.Equal(3, clients.Received.Count(r => r.Groups.Contains(tenant)));
        Assert.Equal(2, clients.Received.Count(r => r.Groups.Contains(line)));
        Assert.All(clients.Received, r => Assert.Equal("BusMoved", r.Message));
    }

    [Fact]
    public async Task Notifier_NeverLimitsBusRemoved()
    {
        var clients = new RecordingHubClients();
        var notifier = new SignalRLiveBusNotifier(new RecordingHubContext(clients), Create(), NullLogger<SignalRLiveBusNotifier>.Instance);
        var line = TrackingGroups.Line(LineId, Direction.Outbound);
        await notifier.BusMovedAsync(TenantId, Moved(0));

        await notifier.BusRemovedAsync(TenantId, new BusRemoved(BusId, LineId, Direction.Outbound, BusRemovedReason.ShiftEnded));
        await notifier.BusRemovedAsync(TenantId, new BusRemoved(BusId, LineId, Direction.Outbound, BusRemovedReason.ShiftEnded));
        await notifier.BusMovedAsync(TenantId, Moved(1));

        Assert.Equal(2, clients.Received.Count(r => r.Message == "BusRemoved" && r.Groups.Contains(line)));
        Assert.Equal(2, clients.Received.Count(r => r.Message == "BusMoved" && r.Groups.Contains(line)));
    }

    private LineBroadcastThrottle Create(TimeSpan? interval = null) =>
        new(new LineBroadcastOptions { LineBroadcastMinInterval = interval ?? Interval }, _time);

    private static BusMoved Moved(
        double seconds,
        Guid? busId = null,
        Direction direction = Direction.Outbound,
        OccupancyLevel? occupancy = OccupancyLevel.Seats) =>
        new(busId ?? BusId, LineId, direction, -17.39, -66.15, 20, 90, Now.AddSeconds(seconds), "12", "9001XYZ", Occupancy: occupancy);

    private sealed class RecordingHubContext(RecordingHubClients clients) : IHubContext<TrackingHub, ITrackingClient>
    {
        public IHubClients<ITrackingClient> Clients => clients;

        public IGroupManager Groups => throw new NotSupportedException();
    }

    private sealed class RecordingHubClients : IHubClients<ITrackingClient>
    {
        public List<(IReadOnlyList<string> Groups, string Message)> Received { get; } = [];

        public ITrackingClient All => throw new NotSupportedException();

        public ITrackingClient AllExcept(IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();

        public ITrackingClient Client(string connectionId) => throw new NotSupportedException();

        public ITrackingClient Clients(IReadOnlyList<string> connectionIds) => throw new NotSupportedException();

        public ITrackingClient Group(string groupName) => new Proxy(this, [groupName]);

        public ITrackingClient GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => throw new NotSupportedException();

        public ITrackingClient Groups(IReadOnlyList<string> groupNames) => new Proxy(this, groupNames);

        public ITrackingClient User(string userId) => throw new NotSupportedException();

        public ITrackingClient Users(IReadOnlyList<string> userIds) => throw new NotSupportedException();

        private sealed class Proxy(RecordingHubClients owner, IReadOnlyList<string> groups) : ITrackingClient
        {
            public Task BusMoved(BusMoved busMoved)
            {
                owner.Received.Add((groups, nameof(BusMoved)));
                return Task.CompletedTask;
            }

            public Task BusRemoved(BusRemoved busRemoved)
            {
                owner.Received.Add((groups, nameof(BusRemoved)));
                return Task.CompletedTask;
            }
        }
    }
}
