namespace MiBus.Application.Tracking.History;

public sealed record ShiftActivity(DateTimeOffset LastRecordedAt, DateTimeOffset LastReceivedAt);

public interface IPositionHistory
{
    Task<IReadOnlyDictionary<Guid, ShiftActivity>> LastActivityAsync(
        IReadOnlyCollection<Guid> shiftIds,
        DateTimeOffset recordedSince,
        CancellationToken cancellationToken);

    Task<double> MeasureTripAsync(
        Guid tripId,
        DateTimeOffset from,
        DateTimeOffset to,
        double simplifyToleranceM,
        CancellationToken cancellationToken);
}
