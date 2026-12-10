using MiBus.Domain;
using MiBus.Domain.Shifts;

namespace MiBus.Application.Tracking.Live;

public enum LiveWriteResult
{
    Updated,

    Stale,

    Unavailable,
}

public sealed record LiveWrite(
    LiveWriteResult Result,
    Direction? MovedFromDirection = null,
    OccupancyLevel? Occupancy = null,
    DateTimeOffset? OccupancyAt = null)
{
    public static readonly LiveWrite Stale = new(LiveWriteResult.Stale);

    public static readonly LiveWrite Unavailable = new(LiveWriteResult.Unavailable);
}

public readonly record struct LiveRead<T>(bool IsAvailable, T Value)
{
    public static LiveRead<T> Unavailable => new(false, default!);

    public static LiveRead<T> Of(T value) => new(true, value);
}

public readonly record struct LiveLineKey(Guid LineId, Direction Direction);

public sealed record LiveTripStart(
    Guid BusId,
    Guid ShiftId,
    Guid LineId,
    Direction OldDirection,
    Guid TripId,
    int TripSequence,
    Direction Direction,
    Guid RouteId);

public sealed record LiveBusRemoval(Guid BusId, Guid LineId, Direction Direction);

public sealed record LiveOccupancy(Guid BusId, Guid ShiftId, OccupancyLevel Level, DateTimeOffset ReportedAt);
