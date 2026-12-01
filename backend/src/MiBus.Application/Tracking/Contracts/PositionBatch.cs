namespace MiBus.Application.Tracking.Contracts;

public sealed record PositionBatch(Guid SessionId, IReadOnlyList<PositionDto> Positions);
