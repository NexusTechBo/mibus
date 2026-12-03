using FluentValidation;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Ingestion;

namespace MiBus.Application.Tracking;

public sealed class PositionIngestionService(
    IValidator<PositionBatch> validator,
    IActiveShiftResolver shifts,
    ILiveBusStore liveBusStore,
    IBusPositionNotifier notifier,
    IPositionIngestionObserver observer,
    TimeProvider timeProvider,
    PositionIngestionOptions options) : IPositionIngestionService
{
    private readonly SessionSequenceRegistry _sessions = new(options.MaxTrackedSessions);

    public async Task<PositionIngestionOutcome> IngestAsync(
        DriverIdentity driver,
        PositionBatch batch,
        PositionTransport transport,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(driver);
        ArgumentNullException.ThrowIfNull(batch);

        var validation = await validator.ValidateAsync(batch, cancellationToken);
        if (!validation.IsValid)
        {
            return PositionIngestionOutcome.Invalid(validation.ToDictionary().AsReadOnly());
        }

        var shift = await shifts.ResolveAsync(driver.TenantId, driver.DriverId, cancellationToken);
        if (shift is null)
        {
            return PositionIngestionOutcome.WithoutActiveShift();
        }

        cancellationToken.ThrowIfCancellationRequested();

        var receivedAt = timeProvider.GetUtcNow();
        var sender = new PositionSender(driver.TenantId, driver.DriverId, shift.ShiftId, shift.BusId, shift.LineId);
        var (outcomes, trips) = Classify(driver, shift, batch, receivedAt);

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
        if (newestIndex >= 0 && shift.IsActive)
        {
            var newest = positions[newestIndex];
            var busMoved = new BusMoved(
                shift.BusId,
                shift.LineId,
                trips[newestIndex]!.Direction,
                newest.Lat,
                newest.Lng,
                newest.SpeedKmh,
                newest.Heading,
                newest.RecordedAt);

            if (await liveBusStore.TryUpdateAsync(driver.TenantId, busMoved, CancellationToken.None))
            {
                await notifier.NotifyBusMovedAsync(busMoved, CancellationToken.None);
                broadcastIndex = newestIndex;
            }
        }

        var processed = new ProcessedPosition[outcomes.Length];
        for (var i = 0; i < outcomes.Length; i++)
        {
            processed[i] = new ProcessedPosition(
                positions[i], outcomes[i], i == broadcastIndex, sanitizedFields[i], trips[i]?.Direction);
        }

        observer.OnBatchProcessed(new ProcessedBatch(sender, transport, batch.SessionId, receivedAt, shift.IsActive, processed));

        var rejected = outcomes.Length - accepted - duplicates;
        var lastSeq = batch.Positions.Max(position => position.Seq);
        return PositionIngestionOutcome.Success(new PositionBatchResult(accepted, duplicates, rejected, lastSeq));
    }

    private (PositionOutcome[] Outcomes, ShiftTripWindow?[] Trips) Classify(
        DriverIdentity driver,
        ShiftAssignment shift,
        PositionBatch batch,
        DateTimeOffset receivedAt)
    {
        var maxRecordedAt = receivedAt + options.MaxFutureSkew;
        var outcomes = new PositionOutcome[batch.Positions.Count];
        var trips = new ShiftTripWindow?[batch.Positions.Count];
        var window = _sessions.GetOrAdd(driver.DriverId, batch.SessionId);

        lock (window)
        {
            window.LastActivityTicks = receivedAt.UtcTicks;
            for (var i = 0; i < outcomes.Length; i++)
            {
                var position = batch.Positions[i];
                trips[i] = shift.TripAt(position.RecordedAt);
                outcomes[i] = !window.TryRegister(position.Seq) ? PositionOutcome.Duplicate
                    : position.RecordedAt > maxRecordedAt ? PositionOutcome.RejectedFutureTimestamp
                    : !HasValidCoordinates(position) ? PositionOutcome.RejectedInvalidCoordinates
                    : !(position.AccuracyM <= options.MaxAccuracyMeters) ? PositionOutcome.RejectedLowAccuracy
                    : trips[i] is null ? PositionOutcome.RejectedOutsideShift
                    : PositionOutcome.Accepted;
            }
        }

        return (outcomes, trips);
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
