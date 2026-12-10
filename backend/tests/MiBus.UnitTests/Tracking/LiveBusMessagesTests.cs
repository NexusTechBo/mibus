using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class LiveBusMessagesTests
{
    private static readonly TimeSpan StaleAfter = new LiveBusOptions().OccupancyStaleAfter;

    private static readonly LiveBusState State = new()
    {
        BusId = BusId,
        TenantId = TenantId,
        LineId = LineId,
        Direction = Direction.Outbound,
        ShiftId = Shift1.ShiftId,
        TripId = Guid.NewGuid(),
        TripSequence = 1,
        RouteId = OutboundRouteId,
        RouteLengthM = 4535,
        InternalNumber = "12",
        Plate = "9001XYZ",
        Lat = -17.39,
        Lng = -66.15,
        RecordedAt = Now.AddSeconds(-3),
        SpeedKmh = 20,
        Heading = 90,
        ProgressM = 1830.4,
        OffRouteM = 25,
        AvgSpeedKmh = 18.24,
        Occupancy = OccupancyLevel.Seats,
        OccupancyAt = Now.AddMinutes(-20),
    };

    [Fact]
    public void ToBusMoved_MapsPublicFieldsAndRounds()
    {
        var moved = LiveBusMessages.ToBusMoved(State, Now, StaleAfter);

        Assert.Equal(
            new BusMoved(BusId, LineId, Direction.Outbound, -17.39, -66.15, 20, 90, Now.AddSeconds(-3), "12", "9001XYZ", 1830, 4535, 18.2, OccupancyLevel.Seats, OutboundRouteId),
            moved);
    }

    [Theory]
    [InlineData(-17.393512345678, -66.157049999991, -17.39351, -66.15705)]
    [InlineData(-17.3935149, -66.1570351, -17.39351, -66.15704)]
    [InlineData(-17.4, -66.15, -17.4, -66.15)]
    public void ToBusMoved_RoundsCoordinatesToFiveDecimals(double lat, double lng, double expectedLat, double expectedLng)
    {
        var moved = LiveBusMessages.ToBusMoved(State with { Lat = lat, Lng = lng }, Now, StaleAfter);

        Assert.Equal((expectedLat, expectedLng), (moved.Lat, moved.Lng));
    }

    [Fact]
    public void ToBusMoved_OccupancyOlderThanTwentyMinutes_IsNull()
    {
        var clock = new ManualTimeProvider(Now);
        Assert.Equal(OccupancyLevel.Seats, LiveBusMessages.ToBusMoved(State, clock.GetUtcNow(), StaleAfter).Occupancy);

        clock.Now = Now.AddSeconds(1);

        Assert.Null(LiveBusMessages.ToBusMoved(State, clock.GetUtcNow(), StaleAfter).Occupancy);
    }

    [Fact]
    public void ToBusMoved_WithoutProjection_HasNullProgress()
    {
        var moved = LiveBusMessages.ToBusMoved(State with { ProgressM = null, RouteLengthM = null, AvgSpeedKmh = null, Occupancy = null }, Now, StaleAfter);

        Assert.Null(moved.ProgressM);
        Assert.Null(moved.RouteLengthM);
        Assert.Null(moved.AvgSpeedKmh);
        Assert.Null(moved.Occupancy);
    }

    [Fact]
    public void BusMoved_ExposesExactlyThePublicProperties()
    {
        string[] expected =
        [
            "BusId", "LineId", "Direction", "Lat", "Lng", "SpeedKmh", "Heading", "RecordedAt",
            "InternalNumber", "Plate", "ProgressM", "RouteLengthM", "AvgSpeedKmh", "Occupancy", "RouteId",
        ];

        Assert.Equal(expected.Order(), typeof(BusMoved).GetProperties().Select(property => property.Name).Order());
        Assert.Equal(
            ["BusId", "Direction", "LineId", "Reason"],
            typeof(BusRemoved).GetProperties().Select(property => property.Name).Order());
    }
}
