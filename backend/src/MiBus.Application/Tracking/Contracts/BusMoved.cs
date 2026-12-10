using MiBus.Domain;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Tracking.Contracts;

public sealed record BusMoved(
    Guid BusId,
    Guid LineId,
    Direction Direction,
    double Lat,
    double Lng,
    double? SpeedKmh,
    double? Heading,
    DateTimeOffset RecordedAt,
    string? InternalNumber = null,
    string? Plate = null,
    int? ProgressM = null,
    int? RouteLengthM = null,
    double? AvgSpeedKmh = null,
    OccupancyLevel? Occupancy = null,
    Guid? RouteId = null);
