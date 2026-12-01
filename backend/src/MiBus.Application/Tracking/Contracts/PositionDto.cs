namespace MiBus.Application.Tracking.Contracts;

public sealed record PositionDto(
    long Seq,
    double Lat,
    double Lng,
    double AccuracyM,
    DateTimeOffset RecordedAt,
    double? SpeedKmh = null,
    double? Heading = null);
