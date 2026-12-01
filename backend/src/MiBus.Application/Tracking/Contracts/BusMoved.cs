using MiBus.Domain;

namespace MiBus.Application.Tracking.Contracts;

public sealed record BusMoved(
    Guid BusId,
    Guid LineId,
    Direction Direction,
    double Lat,
    double Lng,
    double? SpeedKmh,
    double? Heading,
    DateTimeOffset RecordedAt);
