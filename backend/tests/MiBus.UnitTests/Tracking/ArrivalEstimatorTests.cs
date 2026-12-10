using MiBus.Application.Geography;
using MiBus.Application.Public;
using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

public sealed class ArrivalEstimatorTests
{
    private readonly InMemoryLiveBusStore _store = new();
    private readonly CountingRouteSource _routes = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public ArrivalEstimatorTests() =>
        _routes.Add(OutboundRouteId, TestRoutes.Project(TestRoutes.Northward(RouteLongitude, RouteLatitude, 3000), 3000));

    [Fact]
    public async Task Estimate_PicksTheSoonestBusBehindThePassenger_AndCountsRecentBuses()
    {
        var near = LiveBuses.At(1500, "7");
        await AddAsync(
            LiveBuses.At(500, "1"),
            near,
            LiveBuses.At(2500, "2"),
            LiveBuses.At(1800, "3", offRouteM: 400),
            LiveBuses.At(1900, "4", recordedAt: Now.AddMinutes(-3)));
        await _store.SetOccupancyAsync(new LiveOccupancy(near.BusId, near.ShiftId, OccupancyLevel.Full, Now.AddMinutes(-1)), _ct);

        var estimates = await Create().EstimateAsync([Outbound, Inbound], LatAt(2000), RouteLongitude, _ct);

        var outbound = estimates![Outbound];
        Assert.Equal(4, outbound.BusesInService);
        var next = outbound.NextBus!;
        Assert.Equal((near.BusId, "7", 500, 100, OccupancyLevel.Full), (next.BusId, next.InternalNumber, next.DistanceM, next.EtaSeconds, next.Occupancy));
        Assert.Equal(LiveBusMessages.RoundCoordinate(near.Lat), next.Lat);
        Assert.Equal(near.RecordedAt, next.RecordedAt);
        Assert.Equal(new LineArrivalEstimate(0, null), estimates[Inbound]);
        Assert.Equal(1, _store.LineReads);
        Assert.Equal(1, _routes.Calls);
    }

    [Fact]
    public async Task Estimate_WithoutABusComingTowardsThePassenger_HasNoNextBus()
    {
        await AddAsync(LiveBuses.At(2500, "2"));

        var estimates = await Create().EstimateAsync([Outbound], LatAt(1000), RouteLongitude, _ct);

        Assert.Equal(new LineArrivalEstimate(1, null), estimates![Outbound]);
    }

    [Fact]
    public async Task Estimate_WhenTheRouteCannotBeLoaded_SkipsItsBuses()
    {
        _routes.Failing.Add(OutboundRouteId);
        await AddAsync(LiveBuses.At(500, "1"), LiveBuses.At(600, "2"));

        var estimates = await Create().EstimateAsync([Outbound], LatAt(2000), RouteLongitude, _ct);

        Assert.Equal(new LineArrivalEstimate(2, null), estimates![Outbound]);
        Assert.Equal(1, _routes.Calls);
    }

    [Fact]
    public async Task Estimate_WithRedisUnavailable_ReturnsNull()
    {
        _store.Available = false;

        Assert.Null(await Create().EstimateAsync([Outbound], LatAt(2000), RouteLongitude, _ct));
    }

    [Fact]
    public async Task Estimate_WithoutLines_StillReflectsWhetherRedisIsAvailable()
    {
        var estimates = await Create().EstimateAsync([], LatAt(2000), RouteLongitude, _ct);
        _store.Available = false;
        var unavailable = await Create().EstimateAsync([], LatAt(2000), RouteLongitude, _ct);

        Assert.Empty(estimates!);
        Assert.Null(unavailable);
    }

    [Theory]
    [InlineData(null, -66.15, null, "lat")]
    [InlineData(-17.4, null, null, "lng")]
    [InlineData(-16.5, -68.15, null, "lat")]
    [InlineData(-17.4, -66.15, 0, "radiusM")]
    [InlineData(-17.4, -66.15, 2001, "radiusM")]
    public void ArrivalsQuery_IsValidated(double? lat, double? lng, int? radiusM, string property)
    {
        var validator = new PublicArrivalsQueryValidator(Options.Create(new ServiceAreaOptions()));

        var result = validator.Validate(new PublicArrivalsQuery(lat, lng, radiusM));

        Assert.Contains(result.Errors, error => string.Equals(error.PropertyName, property, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ArrivalsQuery_InsideTheAreaWithTheMaximumRadius_IsValid()
    {
        var validator = new PublicArrivalsQueryValidator(Options.Create(new ServiceAreaOptions()));

        Assert.True(validator.Validate(new PublicArrivalsQuery(-17.4, -66.15, PublicLineService.MaxRadiusM)).IsValid);
    }

    private static LiveLineKey Outbound => new(LineId, Direction.Outbound);

    private static LiveLineKey Inbound => new(LineId, Direction.Inbound);

    private static double LatAt(double northM) => TestRoutes.LatitudeAt(RouteLatitude, northM);

    private ArrivalEstimator Create() =>
        new(new LiveLineCache(_store, Uncached, _time), _routes, new EtaOptions(), Uncached, _time, NullLogger<ArrivalEstimator>.Instance);

    private async Task AddAsync(params LiveBusState[] buses)
    {
        foreach (var bus in buses)
        {
            await _store.TryUpdatePositionAsync(bus, _ct);
        }
    }
}
