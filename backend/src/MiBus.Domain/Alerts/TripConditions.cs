namespace MiBus.Domain.Alerts;

public sealed record TripConditions(
    Guid TripId,
    DateTimeOffset LastAt,
    int? LastProgressM,
    int? LastOffRouteM,
    DateTimeOffset? OutsideSince,
    int? PeakOffRouteM,
    DateTimeOffset? InsideSince,
    DateTimeOffset? StoppedSince);
