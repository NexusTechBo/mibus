namespace MiBus.Application.Tracking;

public enum PositionOutcome
{
    Accepted,

    Duplicate,

    RejectedFutureTimestamp,

    RejectedInvalidCoordinates,

    RejectedLowAccuracy,

    RejectedOutsideShift,
}
