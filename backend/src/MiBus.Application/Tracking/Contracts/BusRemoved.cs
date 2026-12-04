using MiBus.Domain;

namespace MiBus.Application.Tracking.Contracts;

public enum BusRemovedReason
{
    DirectionChanged,

    ShiftEnded,
}

public sealed record BusRemoved(Guid BusId, Guid LineId, Direction Direction, BusRemovedReason Reason);
