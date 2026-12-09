namespace MiBus.Application.Tracking.Contracts;

public sealed record PositionBatchResult(
    int Accepted,
    int Duplicates,
    int Rejected,
    long LastSeq,
    BusNeighbors? Neighbors = null,
    BusProgress? Progress = null,
    bool ShiftClosed = false);
