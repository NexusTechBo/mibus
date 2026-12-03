using MiBus.Application.Tracking;
using MiBus.Domain;

namespace MiBus.Infrastructure.Tracking.Poc;

public interface IPocStats
{
    PocStatsSnapshot GetSnapshot();

    IReadOnlyList<PocPositionLogEntry> GetPositionLog();
}

public sealed record PocStatsSnapshot(
    DateTimeOffset GeneratedAt,
    double GapThresholdSeconds,
    IReadOnlyList<PocDeviceStats> Devices);

public sealed record PocDeviceStats(
    Guid BusId,
    Guid LineId,
    Guid DriverId,
    Guid ShiftId,
    Direction? Direction,
    bool ShiftActive,
    PositionTransport Transport,
    long Batches,
    long Received,
    long Accepted,
    long Duplicates,
    long Rejected,
    long RejectedFutureTimestamp,
    long RejectedInvalidCoordinates,
    long RejectedLowAccuracy,
    long RejectedOutsideShift,
    long Broadcast,
    long SanitizedFields,
    int Gaps,
    double MaxGapSeconds,
    PocLatencyStats Latency,
    DateTimeOffset? FirstRecordedAt,
    DateTimeOffset? LastRecordedAt,
    DateTimeOffset? LastReceivedAt);

public sealed record PocLatencyStats(int Samples, double P50Ms, double P95Ms, double MaxMs);

public sealed record PocPositionLogEntry(
    DateTimeOffset ReceivedAt,
    Guid BusId,
    Guid ShiftId,
    Direction? Direction,
    PositionTransport Transport,
    Guid SessionId,
    long Seq,
    DateTimeOffset RecordedAt,
    double Lat,
    double Lng,
    double AccuracyM,
    double? SpeedKmh,
    double? Heading,
    PositionOutcome Outcome,
    bool Broadcast,
    int SanitizedFields);
