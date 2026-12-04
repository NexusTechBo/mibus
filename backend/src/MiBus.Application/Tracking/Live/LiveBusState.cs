using MiBus.Domain;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Tracking.Live;

public readonly record struct ProgressSample(long RecordedAtMs, double ProgressM);

public sealed record LiveBusState
{
    public required Guid BusId { get; init; }

    public required Guid TenantId { get; init; }

    public required Guid LineId { get; init; }

    public required Direction Direction { get; init; }

    public required Guid ShiftId { get; init; }

    public required Guid TripId { get; init; }

    public required int TripSequence { get; init; }

    public required Guid RouteId { get; init; }

    public int? RouteLengthM { get; init; }

    public required string InternalNumber { get; init; }

    public required string Plate { get; init; }

    public required double Lat { get; init; }

    public required double Lng { get; init; }

    public required DateTimeOffset RecordedAt { get; init; }

    public double? SpeedKmh { get; init; }

    public double? Heading { get; init; }

    public double? ProgressM { get; init; }

    public double? OffRouteM { get; init; }

    public double? AvgSpeedKmh { get; init; }

    public IReadOnlyList<ProgressSample> Samples { get; init; } = [];

    public OccupancyLevel? Occupancy { get; init; }

    public DateTimeOffset? OccupancyAt { get; init; }

    public DateTimeOffset? ReceivedAt { get; init; }
}
