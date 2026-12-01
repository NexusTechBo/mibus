using FluentValidation;
using MiBus.Application.Tracking.Contracts;

namespace MiBus.Application.Tracking;

public sealed class PositionIngestionService(
    IValidator<PositionBatch> validator,
    ILiveBusStore liveBusStore,
    IBusPositionNotifier notifier,
    IPositionIngestionObserver observer,
    TimeProvider timeProvider,
    PositionIngestionOptions options) : IPositionIngestionService
{
    private readonly SessionSequenceRegistry _sessions = new(options.MaxTrackedSessions);

    public async Task<PositionIngestionOutcome> IngestAsync(
        PositionSender sender,
        PositionBatch batch,
        PositionTransport transport,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sender);
        ArgumentNullException.ThrowIfNull(batch);

        var receivedAt = timeProvider.GetUtcNow();

        var validation = await validator.ValidateAsync(batch, cancellationToken);
        if (!validation.IsValid)
        {
            return PositionIngestionOutcome.Invalid(validation.ToDictionary().AsReadOnly());
        }

        cancellationToken.ThrowIfCancellationRequested();

        var outcomes = Classify(sender, batch, receivedAt);

        var positions = new PositionDto[outcomes.Length];
        var sanitizedFields = new int[outcomes.Length];
        for (var i = 0; i < outcomes.Length; i++)
        {
            (positions[i], sanitizedFields[i]) = outcomes[i] == PositionOutcome.Accepted
                ? Sanitize(batch.Positions[i])
                : (batch.Positions[i], 0);
        }

        var accepted = 0;
        var duplicates = 0;
        var newestIndex = -1;
        for (var i = 0; i < outcomes.Length; i++)
        {
            switch (outcomes[i])
            {
                case PositionOutcome.Accepted:
                    accepted++;
                    if (newestIndex < 0 || positions[i].RecordedAt > positions[newestIndex].RecordedAt)
                    {
                        newestIndex = i;
                    }

                    break;
                case PositionOutcome.Duplicate:
                    duplicates++;
                    break;
            }
        }

        var broadcastIndex = -1;
        if (newestIndex >= 0)
        {
            var newest = positions[newestIndex];
            var busMoved = new BusMoved(
                sender.BusId,
                sender.LineId,
                sender.Direction,
                newest.Lat,
                newest.Lng,
                newest.SpeedKmh,
                newest.Heading,
                newest.RecordedAt);

            if (await liveBusStore.TryUpdateAsync(sender.TenantId, busMoved, CancellationToken.None))
            {
                await notifier.NotifyBusMovedAsync(busMoved, CancellationToken.None);
                broadcastIndex = newestIndex;
            }
        }

        var processed = new ProcessedPosition[outcomes.Length];
        for (var i = 0; i < outcomes.Length; i++)
        {
            processed[i] = new ProcessedPosition(positions[i], outcomes[i], i == broadcastIndex, sanitizedFields[i]);
        }

        observer.OnBatchProcessed(new ProcessedBatch(sender, transport, batch.SessionId, receivedAt, processed));

        var rejected = outcomes.Length - accepted - duplicates;
        var lastSeq = batch.Positions.Max(position => position.Seq);
        return PositionIngestionOutcome.Success(new PositionBatchResult(accepted, duplicates, rejected, lastSeq));
    }

    private PositionOutcome[] Classify(PositionSender sender, PositionBatch batch, DateTimeOffset receivedAt)
    {
        var maxRecordedAt = receivedAt + options.MaxFutureSkew;
        var outcomes = new PositionOutcome[batch.Positions.Count];
        var window = _sessions.GetOrAdd(sender.BusId, batch.SessionId);

        lock (window)
        {
            window.LastActivityTicks = receivedAt.UtcTicks;
            for (var i = 0; i < outcomes.Length; i++)
            {
                var position = batch.Positions[i];
                outcomes[i] = !window.TryRegister(position.Seq) ? PositionOutcome.Duplicate
                    : position.RecordedAt > maxRecordedAt ? PositionOutcome.RejectedFutureTimestamp
                    : !HasValidCoordinates(position) ? PositionOutcome.RejectedInvalidCoordinates
                    : !(position.AccuracyM <= options.MaxAccuracyMeters) ? PositionOutcome.RejectedLowAccuracy
                    : PositionOutcome.Accepted;
            }
        }

        return outcomes;
    }

    private (PositionDto Position, int SanitizedFields) Sanitize(PositionDto position)
    {
        var speedKmh = position.SpeedKmh is { } speed && speed >= 0 && speed <= options.MaxSpeedKmh ? speed : (double?)null;
        var heading = position.Heading is { } value && value >= 0 && value < 360 ? value : (double?)null;
        var sanitized = (position.SpeedKmh is not null && speedKmh is null ? 1 : 0)
            + (position.Heading is not null && heading is null ? 1 : 0);

        return sanitized == 0
            ? (position, 0)
            : (position with { SpeedKmh = speedKmh, Heading = heading }, sanitized);
    }

    private static bool HasValidCoordinates(PositionDto position) =>
        double.IsFinite(position.Lat) && position.Lat is >= -90 and <= 90
        && double.IsFinite(position.Lng) && position.Lng is >= -180 and <= 180;
}
