using MiBus.Application.Tracking.Ingestion;
using MiBus.Domain;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class ShiftAssignmentTests
{
    private static readonly DateTimeOffset Start = Now.AddHours(-2);
    private static readonly ShiftTripWindow First = new(Guid.NewGuid(), 1, Direction.Outbound, OutboundRouteId, Start);
    private static readonly ShiftTripWindow Second = new(Guid.NewGuid(), 2, Direction.Inbound, InboundRouteId, Start.AddMinutes(50));
    private static readonly ShiftTripWindow Third = new(Guid.NewGuid(), 3, Direction.Outbound, OutboundRouteId, Start.AddMinutes(95));

    private static readonly ShiftAssignment Active = Shift1 with { StartedAt = Start, Trips = [Third, First, Second] };

    public static TheoryData<int, int?> Offsets => new()
    {
        { -61, null },
        { -60, 1 },
        { 0, 1 },
        { 49 * 60, 1 },
        { 50 * 60, 2 },
        { 94 * 60, 2 },
        { 95 * 60, 3 },
        { 24 * 3600, 3 },
    };

    [Theory]
    [MemberData(nameof(Offsets))]
    public void TripAt_AssignsByRecordedAt_WithOneMinuteOfToleranceBeforeTheStart(int secondsFromStart, int? expectedSequence)
    {
        Assert.Equal(expectedSequence, Active.TripAt(Start.AddSeconds(secondsFromStart))?.Sequence);
    }

    [Fact]
    public void TripAt_AfterTheEndOfAClosedShift_ToleratesTenSecondsOfClockSkew()
    {
        var closed = Active with { EndedAt = Start.AddHours(2) };

        Assert.Equal(3, closed.TripAt(Start.AddHours(2))?.Sequence);
        Assert.Equal(3, closed.TripAt(Start.AddHours(2).AddSeconds(10))?.Sequence);
        Assert.Null(closed.TripAt(Start.AddHours(2).AddSeconds(10).AddTicks(1)));
        Assert.False(closed.IsActive);
    }

    [Fact]
    public void TripAt_WithoutTrips_IsNull()
    {
        Assert.Null((Active with { Trips = [] }).TripAt(Start));
    }

    [Fact]
    public void ClosedShift_AcceptsPositionsDuringThirtyMinutes()
    {
        var endedAt = Now.AddMinutes(-10);
        var closed = Active with { EndedAt = endedAt };

        Assert.True(Active.AcceptsPositionsAt(Now.AddDays(1)));
        Assert.True(closed.AcceptsPositionsAt(endedAt.AddMinutes(29)));
        Assert.False(closed.AcceptsPositionsAt(endedAt.AddMinutes(30)));
    }

    [Fact]
    public void Cache_ExpiresAfterFifteenSecondsAndInvalidatesPerDriver()
    {
        var cache = new ActiveShiftCache();
        var other = Guid.NewGuid();

        cache.Set(Driver1.DriverId, cache.Generation, Active, Now);
        cache.Set(other, cache.Generation, null, Now);

        Assert.True(cache.TryGet(Driver1.DriverId, Now.AddSeconds(14), out var cached));
        Assert.Same(Active, cached);
        Assert.True(cache.TryGet(other, Now, out var negative));
        Assert.Null(negative);
        Assert.False(cache.TryGet(Driver1.DriverId, Now.AddSeconds(15), out _));

        cache.Invalidate(other);
        Assert.False(cache.TryGet(other, Now, out _));
        Assert.True(cache.TryGet(Driver1.DriverId, Now, out _));
    }

    [Fact]
    public void Cache_DoesNotStoreAReadThatRacedWithAnInvalidation()
    {
        var cache = new ActiveShiftCache();
        var generationBeforeRead = cache.Generation;

        cache.Invalidate(Driver1.DriverId);
        cache.Set(Driver1.DriverId, generationBeforeRead, Active, Now);

        Assert.False(cache.TryGet(Driver1.DriverId, Now, out _));
    }
}
