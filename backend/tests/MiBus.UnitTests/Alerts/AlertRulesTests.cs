using MiBus.Domain.Alerts;

namespace MiBus.UnitTests.Alerts;

public sealed class AlertRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 15, 0, 0, TimeSpan.Zero);
    private static readonly Guid TripId = Guid.CreateVersion7();
    private static readonly AlertThresholds Defaults = AlertThresholds.Default;

    [Fact]
    public void OffRoute_OpensAfterThreeMinutesOutside_FromTheFirstPositionOutside()
    {
        var since = Now.AddMinutes(-3);

        Assert.Equal(since, AlertRules.OffRouteSince(Conditions(lastOffRouteM: 450, outsideSince: since), Defaults));
    }

    [Theory]
    [InlineData(450, -179)]
    [InlineData(300, -600)]
    [InlineData(299, -600)]
    public void OffRoute_DoesNotOpenBeforeTheTimeOrWithinTheThreshold(int lastOffRouteM, int outsideSecondsAgo) =>
        Assert.Null(AlertRules.OffRouteSince(Conditions(lastOffRouteM: lastOffRouteM, outsideSince: Now.AddSeconds(outsideSecondsAgo)), Defaults));

    [Fact]
    public void OffRoute_UsesTheCentralThresholds_AndCanBeDisabled()
    {
        var conditions = Conditions(lastOffRouteM: 450, outsideSince: Now.AddMinutes(-2));

        Assert.NotNull(AlertRules.OffRouteSince(conditions, Defaults with { OffRouteM = 400, OffRouteMinutes = 2 }));
        Assert.Null(AlertRules.OffRouteSince(conditions, Defaults with { OffRouteM = 500, OffRouteMinutes = 2 }));
        Assert.Null(AlertRules.OffRouteSince(conditions, Defaults with { OffRouteEnabled = false, OffRouteMinutes = 1 }));
        Assert.Null(AlertRules.OffRouteSince(null, Defaults));
    }

    [Fact]
    public void OffRoute_ResolvesOnlyAfterAMinuteBackOnTheRoute()
    {
        var resolveAfter = TimeSpan.FromMinutes(1);

        Assert.False(AlertRules.OffRouteResolved(Conditions(lastOffRouteM: 20, insideSince: Now.AddSeconds(-59)), Defaults, resolveAfter));
        Assert.True(AlertRules.OffRouteResolved(Conditions(lastOffRouteM: 20, insideSince: Now.AddSeconds(-60)), Defaults, resolveAfter));
        Assert.False(AlertRules.OffRouteResolved(Conditions(lastOffRouteM: 350, insideSince: null), Defaults, resolveAfter));
        Assert.False(AlertRules.OffRouteResolved(null, Defaults, resolveAfter));
    }

    [Fact]
    public void Stopped_OpensAfterTenMinutesInTheMiddleOfTheRoute()
    {
        var since = Now.AddMinutes(-10);

        Assert.Equal(since, AlertRules.StoppedSince(Conditions(lastProgressM: 2000, lastOffRouteM: 10, stoppedSince: since), Defaults, 4000));
        Assert.Null(AlertRules.StoppedSince(Conditions(lastProgressM: 2000, lastOffRouteM: 10, stoppedSince: Now.AddMinutes(-9)), Defaults, 4000));
    }

    [Theory]
    [InlineData(299)]
    [InlineData(3701)]
    [InlineData(0)]
    public void Stopped_AtTheEndsOfTheRoute_DoesNotOpen(int progressM) =>
        Assert.Null(AlertRules.StoppedSince(Conditions(lastProgressM: progressM, lastOffRouteM: 10, stoppedSince: Now.AddMinutes(-30)), Defaults, 4000));

    [Fact]
    public void Stopped_OffTheRouteOrWithoutRoute_DoesNotOpen()
    {
        var stoppedSince = Now.AddMinutes(-30);

        Assert.Null(AlertRules.StoppedSince(Conditions(lastProgressM: 2000, lastOffRouteM: 301, stoppedSince: stoppedSince), Defaults, 4000));
        Assert.Null(AlertRules.StoppedSince(Conditions(lastProgressM: 2000, lastOffRouteM: 10, stoppedSince: stoppedSince), Defaults, null));
        Assert.Null(AlertRules.StoppedSince(Conditions(lastProgressM: 2000, lastOffRouteM: 10, stoppedSince: stoppedSince), Defaults with { StoppedEnabled = false }, 4000));
    }

    [Fact]
    public void Stopped_ClosesWhenTheBusMovesOnReachesAnEndOrChangesTrip()
    {
        var other = Guid.CreateVersion7();

        Assert.False(AlertRules.StoppedResolved(TripId, 2000, TripId, Conditions(lastProgressM: 2080), Defaults, 4000));
        Assert.True(AlertRules.StoppedResolved(TripId, 2000, TripId, Conditions(lastProgressM: 2101), Defaults, 4000));
        Assert.True(AlertRules.StoppedResolved(TripId, 3650, TripId, Conditions(lastProgressM: 3710), Defaults, 4000));
        Assert.True(AlertRules.StoppedResolved(TripId, 2000, other, null, Defaults, 4000));
        Assert.True(AlertRules.StoppedResolved(TripId, 2000, null, null, Defaults, 4000));
        Assert.False(AlertRules.StoppedResolved(TripId, 2000, TripId, null, Defaults, 4000));
    }

    [Fact]
    public void MaybeStopped_NeedsASlowBusInTheMiddleOfTheRoute()
    {
        Assert.True(AlertRules.MaybeStopped(0.5, 20, 2000, 10, 4000, Defaults));
        Assert.True(AlertRules.MaybeStopped(null, 1, 2000, 10, 4000, Defaults));
        Assert.False(AlertRules.MaybeStopped(12, 0, 2000, 10, 4000, Defaults));
        Assert.False(AlertRules.MaybeStopped(0, 0, 100, 10, 4000, Defaults));
        Assert.False(AlertRules.MaybeStopped(0, 0, 2000, 400, 4000, Defaults));
        Assert.False(AlertRules.MaybeStopped(null, null, 2000, 10, 4000, Defaults));
    }

    [Fact]
    public void MaybeOffRoute_ComparesWithTheThreshold()
    {
        Assert.True(AlertRules.MaybeOffRoute(301, Defaults));
        Assert.False(AlertRules.MaybeOffRoute(300, Defaults));
        Assert.False(AlertRules.MaybeOffRoute(null, Defaults));
        Assert.False(AlertRules.MaybeOffRoute(900, Defaults with { OffRouteEnabled = false }));
    }

    [Fact]
    public void NoSignal_OpensAfterTwoMinutesWithoutSignal_SinceTheLastSignalOrTheStart()
    {
        var started = Now.AddMinutes(-30);
        var last = Now.AddMinutes(-2).AddSeconds(-1);

        Assert.Equal(last, AlertRules.NoSignalSince(started, last, Defaults, Now));
        Assert.Null(AlertRules.NoSignalSince(started, Now.AddSeconds(-110), Defaults, Now));
        Assert.Equal(started, AlertRules.NoSignalSince(started, null, Defaults, Now));
        Assert.Null(AlertRules.NoSignalSince(Now.AddSeconds(-90), null, Defaults, Now));
        Assert.Null(AlertRules.NoSignalSince(started, null, Defaults with { NoSignalEnabled = false }, Now));
    }

    [Fact]
    public void NoSignal_ClosesWithAnySignalAfterItStarted()
    {
        var started = Now.AddMinutes(-5);

        Assert.True(AlertRules.NoSignalResolved(started, started.AddMilliseconds(1)));
        Assert.False(AlertRules.NoSignalResolved(started, started));
        Assert.False(AlertRules.NoSignalResolved(started, null));
    }

    private static TripConditions Conditions(
        int? lastProgressM = 1000,
        int? lastOffRouteM = 0,
        DateTimeOffset? outsideSince = null,
        DateTimeOffset? insideSince = null,
        DateTimeOffset? stoppedSince = null) =>
        new(TripId, Now, lastProgressM, lastOffRouteM, outsideSince, lastOffRouteM, insideSince, stoppedSince);
}
