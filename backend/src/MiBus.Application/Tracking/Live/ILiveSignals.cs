namespace MiBus.Application.Tracking.Live;

public interface ILiveSignals
{
    void MarkSeen(Guid shiftId, DateTimeOffset receivedAt);

    Task<LiveRead<IReadOnlyDictionary<Guid, DateTimeOffset>>> LastSeenAsync(
        IReadOnlyCollection<Guid> shiftIds,
        CancellationToken cancellationToken);

    Task ReportHistoryBehindAsync(TimeSpan ttl, CancellationToken cancellationToken);

    Task<LiveRead<bool>> IsHistoryBehindAsync(CancellationToken cancellationToken);
}
