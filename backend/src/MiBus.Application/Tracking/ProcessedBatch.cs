using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;

namespace MiBus.Application.Tracking;

public sealed record ProcessedBatch(
    PositionSender Sender,
    PositionTransport Transport,
    Guid SessionId,
    DateTimeOffset ReceivedAt,
    bool ShiftActive,
    IReadOnlyList<ProcessedPosition> Positions);

public sealed record ProcessedPosition(
    PositionDto Position,
    PositionOutcome Outcome,
    bool Broadcast,
    int SanitizedFields = 0,
    Direction? Direction = null,
    double? ProgressM = null,
    double? OffRouteM = null,
    Guid? TripId = null);
