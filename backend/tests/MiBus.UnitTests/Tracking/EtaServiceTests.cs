using FluentValidation;
using MiBus.Application.Geography;
using MiBus.Application.Public;
using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Application.Tracking.Live;
using MiBus.Application.Tracking.Projection;
using MiBus.Domain;
using MiBus.Domain.Shifts;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using static MiBus.UnitTests.Tracking.TrackingData;

namespace MiBus.UnitTests.Tracking;

internal sealed class FakePublicLines(params Guid[] lineIds) : IPublicLineDirectory
{
    public ValueTask<bool> IsPublicAsync(Guid lineId, CancellationToken cancellationToken) => ValueTask.FromResult(lineIds.Contains(lineId));
}

internal sealed class CountingRouteSource : IRouteProjectionSource
{
    private readonly Dictionary<Guid, (Guid TenantId, ProjectedRoute Route)> _routes = [];

    public int Calls { get; private set; }

    public HashSet<Guid> Failing { get; } = [];

    public void Add(Guid routeId, ProjectedRoute route, Guid? tenantId = null) => _routes[routeId] = (tenantId ?? TenantId, route);

    public ValueTask<ProjectedRoute?> GetAsync(Guid tenantId, Guid routeId, CancellationToken cancellationToken)
    {
        Calls++;
        if (Failing.Contains(routeId))
        {
            throw new InvalidOperationException("Base no disponible (simulada).");
        }

        return ValueTask.FromResult(_routes.TryGetValue(routeId, out var known) && known.TenantId == tenantId ? known.Route : null);
    }
}

internal static class LiveBuses
{
    public static LiveBusState At(
        double? progressM,
        string number,
        Guid? routeId = null,
        DateTimeOffset? recordedAt = null,
        double? avgSpeedKmh = 18,
        double? speedKmh = 20,
        double? offRouteM = 5,
        int tripSequence = 1,
        Guid? busId = null,
        Guid? tenantId = null,
        OccupancyLevel? occupancy = null) =>
        new()
        {
            BusId = busId ?? Guid.NewGuid(),
            TenantId = tenantId ?? TenantId,
            LineId = LineId,
            Direction = Direction.Outbound,
            ShiftId = Guid.NewGuid(),
            TripId = Guid.NewGuid(),
            TripSequence = tripSequence,
            RouteId = routeId ?? OutboundRouteId,
            RouteLengthM = 3000,
            InternalNumber = number,
            Plate = "P" + number,
            Lat = TestRoutes.LatitudeAt(RouteLatitude, progressM ?? 0),
            Lng = RouteLongitude,
            RecordedAt = recordedAt ?? Now.AddSeconds(-5),
            SpeedKmh = speedKmh,
            ProgressM = progressM,
            OffRouteM = offRouteM,
            AvgSpeedKmh = avgSpeedKmh,
            Occupancy = occupancy,
            OccupancyAt = occupancy is null ? null : Now.AddMinutes(-1),
        };
}

public sealed class EtaServiceTests
{
    private static readonly Guid OtherRouteId = Guid.Parse("00000000-0000-0000-0000-0000000e0003");

    private readonly InMemoryLiveBusStore _store = new();
    private readonly CountingRouteSource _routes = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public EtaServiceTests() =>
        _routes.Add(OutboundRouteId, TestRoutes.Project(TestRoutes.Northward(RouteLongitude, RouteLatitude, 3000), 3000));

    private EtaService CreateService(params Guid[] publicLines) =>
        new(
            new FakePublicLines(publicLines.Length == 0 ? [LineId] : publicLines),
            new LiveLineCache(_store, Uncached, _time),
            _routes,
            new LineEtaQueryValidator(Options.Create(new ServiceAreaOptions())),
            new EtaOptions(),
            Uncached,
            _time,
            NullLogger<EtaService>.Instance);

    private static LineEtaQuery PassengerAt(double progressM, double eastM = 0, Direction direction = Direction.Outbound) =>
        new(direction, TestRoutes.LatitudeAt(RouteLatitude, progressM), TestRoutes.LongitudeEast(RouteLongitude, RouteLatitude, eastM));

    private async Task AddAsync(params LiveBusState[] buses)
    {
        foreach (var bus in buses)
        {
            await _store.TryUpdatePositionAsync(bus, _ct);
        }
    }

    [Fact]
    public async Task Get_OnlyUsesRecentOnRouteBusesBehindThePassenger()
    {
        var behind = LiveBuses.At(500, "1");
        await AddAsync(
            behind,
            LiveBuses.At(600, "2", recordedAt: Now.AddMinutes(-3)),
            LiveBuses.At(700, "3", offRouteM: 400),
            LiveBuses.At(null, "4"),
            LiveBuses.At(2500, "5"));

        var eta = await CreateService().GetAsync(LineId, PassengerAt(2000), _ct);

        var bus = Assert.Single(eta!.Buses);
        Assert.Equal(behind.BusId, bus.BusId);
        Assert.Equal(("1", "P1", OutboundRouteId, 500, 1500), (bus.InternalNumber, bus.Plate, bus.RouteId, bus.ProgressM, bus.DistanceM));
        Assert.Equal(18.0, bus.SpeedKmhUsed);
        Assert.Equal(300, bus.EtaSeconds);
        Assert.Equal(Now.AddSeconds(-5), bus.RecordedAt);
        Assert.Equal((OutboundRouteId, 3000, 2000, 0, false), (eta.RouteId, eta.RouteLengthM, eta.PassengerProgressM, eta.DistanceToRouteM, eta.FarFromRoute));
        Assert.Equal(Now, eta.ComputedAt);
        Assert.Equal((LineId, Direction.Outbound), (eta.LineId, eta.Direction));
    }

    [Theory]
    [InlineData(5.0, 30.0, 10.0)]
    [InlineData(100.0, 30.0, 60.0)]
    [InlineData(null, 30.0, 30.0)]
    [InlineData(null, null, 10.0)]
    [InlineData(25.5, 50.0, 25.5)]
    public async Task Get_ClampsTheSpeedBetween10And60(double? average, double? gps, double expected)
    {
        await AddAsync(LiveBuses.At(1000, "1", avgSpeedKmh: average, speedKmh: gps));

        var eta = await CreateService().GetAsync(LineId, PassengerAt(2000), _ct);

        var bus = Assert.Single(eta!.Buses);
        Assert.Equal(expected, bus.SpeedKmhUsed);
        Assert.Equal((int)Math.Ceiling(Math.Round(1000 / (expected / 3.6), 6)), bus.EtaSeconds);
    }

    [Fact]
    public async Task Get_OrdersByEtaAndReturnsAtMostFive()
    {
        var buses = Enumerable.Range(1, 7).Select(i => LiveBuses.At(i * 200, i.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToArray();
        await AddAsync(buses);

        var eta = await CreateService().GetAsync(LineId, PassengerAt(2000), _ct);

        Assert.Equal(["7", "6", "5", "4", "3"], eta!.Buses.Select(bus => bus.InternalNumber));
        Assert.True(eta.Buses.Zip(eta.Buses.Skip(1)).All(pair => pair.First.EtaSeconds <= pair.Second.EtaSeconds));
    }

    [Fact]
    public async Task Get_WithTwoRouteVersions_UsesEachBusRouteAndReportsTheRouteWithMoreBuses()
    {
        _routes.Add(OtherRouteId, TestRoutes.Project(TestRoutes.Northward(RouteLongitude, TestRoutes.LatitudeAt(RouteLatitude, -1000), 4000), 4000));
        await AddAsync(
            LiveBuses.At(500, "1"),
            LiveBuses.At(2500, "2", routeId: OtherRouteId, tripSequence: 3),
            LiveBuses.At(2600, "3", routeId: OtherRouteId, tripSequence: 2));

        var eta = await CreateService().GetAsync(LineId, PassengerAt(2000), _ct);

        Assert.Equal((OtherRouteId, 4000, 3000), (eta!.RouteId, eta.RouteLengthM, eta.PassengerProgressM));
        Assert.Equal(
            [("3", OtherRouteId, 400), ("2", OtherRouteId, 500), ("1", OutboundRouteId, 1500)],
            eta.Buses.Select(bus => (bus.InternalNumber, bus.RouteId, bus.DistanceM)));
        Assert.Equal(2, _routes.Calls);
    }

    [Fact]
    public async Task Get_PassengerFarFromTheRoute_FlagsItAndStillEstimates()
    {
        await AddAsync(LiveBuses.At(500, "1"));

        var eta = await CreateService().GetAsync(LineId, PassengerAt(2000, eastM: 600), _ct);

        Assert.True(eta!.FarFromRoute);
        Assert.InRange(eta.DistanceToRouteM!.Value, 590, 610);
        Assert.Single(eta.Buses);
    }

    [Fact]
    public async Task Get_WithoutBuses_ReturnsAnEmptyListAndNullRouteDataWithoutLoadingRoutes()
    {
        await AddAsync(LiveBuses.At(500, "1", recordedAt: Now.AddMinutes(-5)));

        var eta = await CreateService().GetAsync(LineId, PassengerAt(2000), _ct);

        Assert.Empty(eta!.Buses);
        Assert.Equal(((Guid?)null, (int?)null, (int?)null, (int?)null, false), (eta.RouteId, eta.RouteLengthM, eta.PassengerProgressM, eta.DistanceToRouteM, eta.FarFromRoute));
        Assert.Equal(0, _routes.Calls);
    }

    [Fact]
    public async Task Get_ABusOfAnotherTenantWithTheSameRoute_IsIgnored()
    {
        var own = LiveBuses.At(500, "1");
        await AddAsync(own, LiveBuses.At(600, "2", tenantId: Guid.NewGuid()));

        var eta = await CreateService().GetAsync(LineId, PassengerAt(2000), _ct);

        Assert.Equal(own.BusId, Assert.Single(eta!.Buses).BusId);
    }

    [Fact]
    public async Task Get_ReturnsTheCurrentOccupancy()
    {
        var bus = LiveBuses.At(500, "1");
        await AddAsync(bus);
        await _store.SetOccupancyAsync(new LiveOccupancy(bus.BusId, bus.ShiftId, OccupancyLevel.Full, Now.AddMinutes(-1)), _ct);

        var eta = await CreateService().GetAsync(LineId, PassengerAt(2000), _ct);

        Assert.Equal(OccupancyLevel.Full, Assert.Single(eta!.Buses).Occupancy);
    }

    [Fact]
    public async Task Get_LineThatIsNotPublic_ReturnsNull()
    {
        await AddAsync(LiveBuses.At(500, "1"));

        Assert.Null(await CreateService(Guid.NewGuid()).GetAsync(LineId, PassengerAt(2000), _ct));
    }

    [Fact]
    public async Task Get_WithLiveStateUnavailable_Throws()
    {
        _store.Available = false;

        await Assert.ThrowsAsync<LiveStateUnavailableException>(() => CreateService().GetAsync(LineId, PassengerAt(2000), _ct));
    }

    [Theory]
    [InlineData(null, -17.39, -66.15, "Dir")]
    [InlineData(Direction.Outbound, null, -66.15, "Lat")]
    [InlineData(Direction.Outbound, -17.39, null, "Lng")]
    [InlineData(Direction.Outbound, -16.5, -68.15, "lat")]
    [InlineData((Direction)7, -17.39, -66.15, "Dir")]
    public async Task Get_InvalidQuery_IsRejected(Direction? direction, double? lat, double? lng, string property)
    {
        var error = await Assert.ThrowsAsync<ValidationException>(() => CreateService().GetAsync(LineId, new LineEtaQuery(direction, lat, lng), _ct));

        Assert.Contains(error.Errors, failure => failure.PropertyName == property);
    }

    [Fact]
    public async Task Get_WhenARouteFailsToLoad_SkipsItsBuses_AndWhenAllFail_IsUnavailable()
    {
        _routes.Add(OtherRouteId, TestRoutes.Project(TestRoutes.Northward(RouteLongitude, RouteLatitude, 3000), 3000));
        var kept = LiveBuses.At(500, "1", routeId: OtherRouteId);
        await AddAsync(kept, LiveBuses.At(600, "2"));
        _routes.Failing.Add(OutboundRouteId);

        var partial = await CreateService().GetAsync(LineId, PassengerAt(2000), _ct);
        _routes.Failing.Add(OtherRouteId);

        Assert.Equal(kept.BusId, Assert.Single(partial!.Buses).BusId);
        await Assert.ThrowsAsync<LiveStateUnavailableException>(() => CreateService().GetAsync(LineId, PassengerAt(2000), _ct));
    }
}
