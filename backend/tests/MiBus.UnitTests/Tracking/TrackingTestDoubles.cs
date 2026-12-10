using MiBus.Application.Tracking;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Application.Tracking.Live;
using MiBus.Application.Tracking.Neighbors;
using MiBus.Application.Tracking.Projection;
using MiBus.Domain;
using MiBus.Infrastructure.Geography;
using NetTopologySuite.Geometries;

namespace MiBus.UnitTests.Tracking;

internal sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class RecordingNotifier : ILiveBusNotifier
{
    public List<BusMoved> Sent { get; } = [];

    public List<(Guid TenantId, BusRemoved Removed)> Removed { get; } = [];

    public List<Guid> Tenants { get; } = [];

    public Task BusMovedAsync(Guid tenantId, BusMoved busMoved)
    {
        lock (Sent)
        {
            Sent.Add(busMoved);
            Tenants.Add(tenantId);
        }

        return Task.CompletedTask;
    }

    public Task BusRemovedAsync(Guid tenantId, BusRemoved busRemoved)
    {
        lock (Removed)
        {
            Removed.Add((tenantId, busRemoved));
        }

        return Task.CompletedTask;
    }
}

internal sealed class RecordingObserver : IPositionIngestionObserver
{
    public List<ProcessedBatch> Batches { get; } = [];

    public void OnBatchProcessed(ProcessedBatch batch) => Batches.Add(batch);
}

internal sealed class FakeShiftResolver : IActiveShiftResolver
{
    private readonly Dictionary<Guid, ShiftAssignment?> _shifts = [];

    public int Calls { get; private set; }

    public void Set(ShiftAssignment? shift, Guid? driverId = null) => _shifts[driverId ?? shift!.DriverId] = shift;

    public ValueTask<ShiftAssignment?> ResolveAsync(Guid tenantId, Guid driverId, CancellationToken cancellationToken)
    {
        Calls++;
        return ValueTask.FromResult(
            _shifts.TryGetValue(driverId, out var shift) && shift?.TenantId == tenantId ? shift : null);
    }
}

internal sealed class FakeRouteSource : IRouteProjectionSource
{
    private readonly Dictionary<Guid, ProjectedRoute> _routes = [];

    public void Add(Guid routeId, ProjectedRoute route) => _routes[routeId] = route;

    public ValueTask<ProjectedRoute?> GetAsync(Guid tenantId, Guid routeId, CancellationToken cancellationToken) =>
        ValueTask.FromResult(_routes.GetValueOrDefault(routeId));
}

internal sealed class NullNeighborService : INeighborService
{
    public static readonly NullNeighborService Instance = new();

    public ValueTask<BusNeighbors?> ForBatchAsync(LiveBusState state, CancellationToken cancellationToken) => ValueTask.FromResult<BusNeighbors?>(null);

    public Task<BusNeighbors?> ComputeAsync(LiveBusState state, CancellationToken cancellationToken) => Task.FromResult<BusNeighbors?>(null);
}

internal sealed class RecordingRelay : ILiveEventRelay
{
    private readonly HashSet<Guid> _claimed = [];

    public List<ShiftClosedRelay> Published { get; } = [];

    public Task<bool> PublishShiftClosedAsync(ShiftClosedRelay message, CancellationToken cancellationToken)
    {
        Published.Add(message);
        return Task.FromResult(true);
    }

    public Task<bool> TryClaimAsync(Guid eventId, CancellationToken cancellationToken)
    {
        lock (_claimed)
        {
            return Task.FromResult(_claimed.Add(eventId));
        }
    }
}

internal sealed class RecordingSignals : ILiveSignals
{
    public Dictionary<Guid, DateTimeOffset> Seen { get; } = [];

    public bool Available { get; set; } = true;

    public bool HistoryBehind { get; set; }

    public void MarkSeen(Guid shiftId, DateTimeOffset receivedAt)
    {
        lock (Seen)
        {
            Seen[shiftId] = receivedAt;
        }
    }

    public Task<LiveRead<IReadOnlyDictionary<Guid, DateTimeOffset>>> LastSeenAsync(
        IReadOnlyCollection<Guid> shiftIds,
        CancellationToken cancellationToken) =>
        Task.FromResult(Available
            ? LiveRead<IReadOnlyDictionary<Guid, DateTimeOffset>>.Of(Seen.Where(pair => shiftIds.Contains(pair.Key)).ToDictionary())
            : LiveRead<IReadOnlyDictionary<Guid, DateTimeOffset>>.Unavailable);

    public Task ReportHistoryBehindAsync(TimeSpan ttl, CancellationToken cancellationToken)
    {
        HistoryBehind = true;
        return Task.CompletedTask;
    }

    public Task<LiveRead<bool>> IsHistoryBehindAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Available ? LiveRead<bool>.Of(HistoryBehind) : LiveRead<bool>.Unavailable);
}

internal sealed class FakeShiftStatus : IShiftStatusReader
{
    public bool Active { get; set; }

    public bool Fails { get; set; }

    public Task<bool> IsActiveAsync(Guid tenantId, Guid shiftId, CancellationToken cancellationToken) =>
        Fails ? throw new InvalidOperationException("Base no disponible (simulada).") : Task.FromResult(Active);
}

internal sealed class RecordingShiftCache : IActiveShiftCache
{
    public List<Guid> Invalidated { get; } = [];

    public void Invalidate(Guid driverId) => Invalidated.Add(driverId);
}

internal static class TestRoutes
{
    public const double MetersPerDegreeLatitude = 111_320;

    public static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);

    public static LineString Northward(double longitude, double latitude, double lengthM, double stepM = 200)
    {
        var steps = (int)Math.Ceiling(lengthM / stepM);
        return Factory.CreateLineString([.. Enumerable.Range(0, steps + 1)
            .Select(step => new Coordinate(longitude, latitude + (Math.Min(step * stepM, lengthM) / MetersPerDegreeLatitude)))]);
    }

    public static LineString Line(params (double Lng, double Lat)[] points) =>
        Factory.CreateLineString([.. points.Select(point => new Coordinate(point.Lng, point.Lat))]);

    public static ProjectedRoute Project(LineString geometry, int? lengthM = null)
    {
        var projector = new Utm19SRouteProjector();
        var draft = projector.Create(geometry, 1);
        return projector.Create(geometry, lengthM ?? (int)Math.Round(draft.ComputedLengthM));
    }

    public static double LatitudeAt(double latitude, double northM) => latitude + (northM / MetersPerDegreeLatitude);

    public static double LongitudeEast(double longitude, double latitude, double eastM) =>
        longitude + (eastM / (MetersPerDegreeLatitude * Math.Cos(latitude * Math.PI / 180)));
}

internal static class TrackingData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 3, 14, 5, 10, TimeSpan.Zero);

    public static LiveBusOptions Uncached => new() { LineReadCacheTtl = TimeSpan.Zero };

    public static readonly Guid TenantId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public static readonly Guid BusId = Guid.Parse("00000000-0000-0000-0000-00000000b001");
    public static readonly Guid LineId = Guid.Parse("00000000-0000-0000-0000-000000000105");
    public static readonly Guid OutboundRouteId = Guid.Parse("00000000-0000-0000-0000-0000000e0001");
    public static readonly Guid InboundRouteId = Guid.Parse("00000000-0000-0000-0000-0000000e0002");

    public const double RouteLongitude = -66.1570;
    public const double RouteLatitude = -17.4000;

    public static readonly DriverIdentity Driver1 = new(TenantId, Guid.Parse("00000000-0000-0000-0000-0000000d0001"));

    public static readonly ShiftAssignment Shift1 = new(
        Guid.Parse("00000000-0000-0000-0000-000000050001"),
        TenantId,
        Driver1.DriverId,
        BusId,
        LineId,
        "12",
        "9001XYZ",
        Now.AddHours(-2),
        null,
        [new ShiftTripWindow(Guid.Parse("00000000-0000-0000-0000-0000000a0001"), 1, Direction.Outbound, OutboundRouteId, Now.AddHours(-2))]);

    public static readonly PositionSender Bus1 = new(TenantId, Driver1.DriverId, Shift1.ShiftId, BusId, LineId);

    public static PositionDto Position(
        long seq,
        DateTimeOffset? recordedAt = null,
        double lat = -17.3935,
        double lng = -66.1570,
        double accuracyM = 8.5,
        double? speedKmh = 23.4,
        double? heading = 270) =>
        new(seq, lat, lng, accuracyM, recordedAt ?? Now.AddSeconds(-10), speedKmh, heading);

    public static PositionDto OnRoute(long seq, DateTimeOffset recordedAt, double progressM, double eastM = 0) =>
        new(
            seq,
            TestRoutes.LatitudeAt(RouteLatitude, progressM),
            TestRoutes.LongitudeEast(RouteLongitude, RouteLatitude, eastM),
            5,
            recordedAt,
            20,
            0);

    public static PositionBatch Batch(Guid sessionId, params PositionDto[] positions) => new(sessionId, positions);
}
