using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

public sealed record ProcessedBatch(
    PositionSender Sender,
    PositionTransport Transport,
    Guid SessionId,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<ProcessedPosition> Positions);

public sealed record ProcessedPosition(
    PositionDto Position,
    PositionOutcome Outcome,
    bool Broadcast,
    int SanitizedFields = 0);
