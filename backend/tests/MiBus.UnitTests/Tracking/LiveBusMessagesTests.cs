using System.Text.Json;
using MiBus.Api.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using Microsoft.AspNetCore.SignalR;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class LiveBusMessagesTests
{
    private static readonly TimeSpan StaleAfter = new LiveBusOptions().OccupancyStaleAfter;

    private static readonly double MaxOffRoute = new EtaOptions().MaxOffRouteM;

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
        var moved = LiveBusMessages.ToBusMoved(State, Now, StaleAfter, MaxOffRoute);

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
        var moved = LiveBusMessages.ToBusMoved(State with { Lat = lat, Lng = lng }, Now, StaleAfter, MaxOffRoute);

        Assert.Equal((expectedLat, expectedLng), (moved.Lat, moved.Lng));
    }

    [Fact]
    public void ToBusMoved_OccupancyOlderThanTwentyMinutes_IsNull()
    {
        var clock = new ManualTimeProvider(Now);
        Assert.Equal(OccupancyLevel.Seats, LiveBusMessages.ToBusMoved(State, clock.GetUtcNow(), StaleAfter, MaxOffRoute).Occupancy);

        clock.Now = Now.AddSeconds(1);

        Assert.Null(LiveBusMessages.ToBusMoved(State, clock.GetUtcNow(), StaleAfter, MaxOffRoute).Occupancy);
    }

    [Fact]
    public void ToBusMoved_WithoutProjection_HasNullProgress()
    {
        var moved = LiveBusMessages.ToBusMoved(State with { ProgressM = null, RouteLengthM = null, AvgSpeedKmh = null, Occupancy = null }, Now, StaleAfter, MaxOffRoute);

        Assert.Null(moved.ProgressM);
        Assert.Null(moved.RouteLengthM);
        Assert.Null(moved.AvgSpeedKmh);
        Assert.Null(moved.Occupancy);
    }

    [Theory]
    [InlineData(300.0, 1830)]
    [InlineData(300.1, null)]
    [InlineData(5000.0, null)]
    public void ToBusMoved_FarFromTheRoute_HidesTheFrozenProgress_WithTheEtaRule(double offRouteM, int? expected)
    {
        var state = State with { OffRouteM = offRouteM };

        var moved = LiveBusMessages.ToBusMoved(state, Now, StaleAfter, MaxOffRoute);

        Assert.Equal(expected, moved.ProgressM);
        Assert.Equal(expected is not null, new EtaOptions().IsUsable(state, Now));
        Assert.Equal(4535, moved.RouteLengthM);
    }

    [Fact]
    public void ToBusMoved_WithoutLimit_KeepsTheProgressOfABusOffTheRoute()
    {
        var moved = LiveBusMessages.ToBusMoved(State with { OffRouteM = 5000 }, Now, StaleAfter, maxOffRouteM: null);

        Assert.Equal(1830, moved.ProgressM);
    }

    [Fact]
    public void LineBusMoved_OfABusOffTheRoute_OmitsProgressInTheHubJson()
    {
        var moved = LiveBusMessages.ToBusMoved(State with { OffRouteM = 400 }, Now, StaleAfter, MaxOffRoute);

        var json = JsonSerializer.SerializeToNode(LiveBusMessages.ToLineBusMoved(moved), HubJsonOptions())!.AsObject();

        Assert.False(json.ContainsKey("progressM"));
    }

    [Fact]
    public void ToLineBusMoved_KeepsTheFieldsThePassengerNeeds()
    {
        var moved = LiveBusMessages.ToBusMoved(State, Now, StaleAfter, MaxOffRoute);

        var line = LiveBusMessages.ToLineBusMoved(moved);

        Assert.Equal(
            new LineBusMoved(BusId, -17.39, -66.15, 20, 90, Now.AddSeconds(-3), "12", 1830, 18.2, OccupancyLevel.Seats, OutboundRouteId),
            line);
    }

    [Fact]
    public void LineBusMoved_ExposesTheReducedProperties_WithoutLineDirectionPlateOrRouteLength()
    {
        string[] expected =
        [
            "BusId", "Lat", "Lng", "SpeedKmh", "Heading", "RecordedAt",
            "InternalNumber", "ProgressM", "AvgSpeedKmh", "Occupancy", "RouteId",
        ];

        Assert.Equal(expected.Order(), typeof(LineBusMoved).GetProperties().Select(property => property.Name).Order());
    }

    [Fact]
    public void LineBusMoved_InTheHubJson_OmitsNullFields_ButBusMovedKeepsThem()
    {
        var options = HubJsonOptions();
        var moved = LiveBusMessages.ToBusMoved(
            State with { SpeedKmh = null, Heading = null, ProgressM = null, AvgSpeedKmh = null, Occupancy = null },
            Now,
            StaleAfter,
            MaxOffRoute);

        var line = JsonSerializer.Serialize(LiveBusMessages.ToLineBusMoved(moved), options);
        var full = JsonSerializer.SerializeToNode(moved, options)!.AsObject();

        Assert.Equal(
            $$"""{"busId":"{{BusId}}","lat":-17.39,"lng":-66.15,"recordedAt":"2026-12-03T14:05:07+00:00","internalNumber":"12","routeId":"{{OutboundRouteId}}"}""",
            line);
        Assert.Null(full["speedKmh"]);
        Assert.True(full.ContainsKey("speedKmh"));
        Assert.True(full.ContainsKey("occupancy"));
    }

    [Fact]
    public void LineBusMoved_InTheHubJson_WritesEveryFieldWithAValue()
    {
        var line = LiveBusMessages.ToLineBusMoved(LiveBusMessages.ToBusMoved(State, Now, StaleAfter, MaxOffRoute));

        var json = JsonSerializer.SerializeToNode(line, HubJsonOptions())!.AsObject();

        Assert.Equal(
            ["busId", "lat", "lng", "speedKmh", "heading", "recordedAt", "internalNumber", "progressM", "avgSpeedKmh", "occupancy", "routeId"],
            json.Select(property => property.Key));
        Assert.Equal("Seats", json["occupancy"]!.GetValue<string>());
    }

    private static JsonSerializerOptions HubJsonOptions()
    {
        var options = new JsonHubProtocolOptions().PayloadSerializerOptions;
        TrackingServiceCollectionExtensions.ConfigureHubJson(options);
        return options;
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
