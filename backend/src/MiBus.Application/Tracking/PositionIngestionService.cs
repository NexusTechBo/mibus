using FluentValidation;
using MiBus.Application.Tracking.Contracts;
using MiBus.Application.Tracking.Eta;
using MiBus.Application.Tracking.Ingestion;
using MiBus.Application.Tracking.Live;
using MiBus.Application.Tracking.Neighbors;
using MiBus.Application.Tracking.Projection;
using Microsoft.Extensions.Logging;

namespace MiBus.Application.Tracking;

public sealed partial class PositionIngestionService(
    IValidator<PositionBatch> validator,
    IActiveShiftResolver shifts,
    ILiveBusStore liveBusStore,
    ILiveBusNotifier notifier,
    IRouteProjectionSource routes,
    IPositionIngestionObserver observer,
    INeighborService neighbors,
    ILiveSignals signals,
    TimeProvider timeProvider,
    PositionIngestionOptions options,
    ProjectionOptions projectionOptions,
    LiveBusOptions liveOptions,
    EtaOptions etaOptions,
    ILogger<PositionIngestionService> logger) : IPositionIngestionService
{
    private static readonly TimeSpan UnavailableLogInterval = TimeSpan.FromSeconds(30);

    private readonly SessionSequenceRegistry _sessions = new(options.MaxTrackedSessions);
    private long _lastUnavailableLogTicks;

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
        if (shift.IsActive)
        {
            signals.MarkSeen(shift.ShiftId, receivedAt);
        }

        var sender = new PositionSender(driver.TenantId, driver.DriverId, shift.ShiftId, shift.BusId, shift.LineId);
        var (outcomes, trips) = Classify(driver, shift, batch, receivedAt);

        var positions = new PositionDto[outcomes.Length];
        var sanitizedFields = new int[outcomes.Length];
        var accepted = 0;
        var duplicates = 0;
        for (var i = 0; i < outcomes.Length; i++)
        {
            (positions[i], sanitizedFields[i]) = outcomes[i] == PositionOutcome.Accepted
                ? Sanitize(batch.Positions[i])
                : (batch.Positions[i], 0);
            switch (outcomes[i])
            {
                case PositionOutcome.Accepted:
                    accepted++;
                    break;
                case PositionOutcome.Duplicate:
                    duplicates++;
                    break;
            }
        }

        var progress = new double?[outcomes.Length];
        var offRoute = new double?[outcomes.Length];
        var (broadcastIndex, current, latest) = accepted > 0
            ? await ProjectAndPublishAsync(shift, positions, outcomes, trips, receivedAt, progress, offRoute)
            : (-1, null, null);

        var processed = new ProcessedPosition[outcomes.Length];
        for (var i = 0; i < outcomes.Length; i++)
        {
            processed[i] = new ProcessedPosition(
                positions[i],
                outcomes[i],
                i == broadcastIndex,
                sanitizedFields[i],
                trips[i]?.Direction,
                progress[i],
                offRoute[i],
                trips[i]?.TripId);
        }

        observer.OnBatchProcessed(new ProcessedBatch(sender, transport, batch.SessionId, receivedAt, shift.IsActive, processed));

        var busNeighbors = current is not null ? await NeighborsAsync(current) : null;
        var rejected = outcomes.Length - accepted - duplicates;
        var lastSeq = batch.Positions.Max(position => position.Seq);
        var busProgress = latest is null ? null : BusProgress.From(latest);
        return PositionIngestionOutcome.Success(
            new PositionBatchResult(accepted, duplicates, rejected, lastSeq, busNeighbors, busProgress, ShiftClosed: !shift.IsActive));
    }

    private async Task<(int BroadcastIndex, LiveBusState? Current, LiveBusState? Latest)> ProjectAndPublishAsync(
        ShiftAssignment shift,
        PositionDto[] positions,
        PositionOutcome[] outcomes,
        ShiftTripWindow?[] trips,
        DateTimeOffset receivedAt,
        double?[] progress,
        double?[] offRoute)
    {
        var order = Enumerable.Range(0, outcomes.Length)
            .Where(i => outcomes[i] == PositionOutcome.Accepted && trips[i] is not null)
            .OrderBy(i => positions[i].RecordedAt)
            .ThenBy(i => i)
            .ToArray();
        if (order.Length == 0)
        {
            return (-1, null, null);
        }

        if (!shift.IsActive)
        {
            await ProjectAsync(shift, positions, trips, order, state: null, receivedAt, progress, offRoute);
            return (-1, null, null);
        }

        var previous = await liveBusStore.GetAsync(shift.BusId, CancellationToken.None);
        var state = previous is { IsAvailable: true, Value: { } stored } && stored.ShiftId == shift.ShiftId ? stored : null;
        var newest = await ProjectAsync(shift, positions, trips, order, state, receivedAt, progress, offRoute);
        if (!previous.IsAvailable)
        {
            ReportUnavailable();
            return (-1, null, newest);
        }

        var write = await liveBusStore.TryUpdatePositionAsync(newest, CancellationToken.None);
        switch (write.Result)
        {
            case LiveWriteResult.Updated:
                if (write.MovedFromDirection is { } previousDirection)
                {
                    await notifier.BusRemovedAsync(
                        shift.TenantId,
                        new BusRemoved(shift.BusId, shift.LineId, previousDirection, BusRemovedReason.DirectionChanged));
                }

                var written = newest with { Occupancy = write.Occupancy, OccupancyAt = write.OccupancyAt };
                await notifier.BusMovedAsync(shift.TenantId, LiveBusMessages.ToBusMoved(written, receivedAt, liveOptions.OccupancyStaleAfter, etaOptions.MaxOffRouteM));
                return (order[^1], written, written);
            case LiveWriteResult.Unavailable:
                ReportUnavailable();
                return (-1, null, newest);
            default:
                return (-1, state, state);
        }
    }

    private async Task<BusNeighbors?> NeighborsAsync(LiveBusState current)
    {
        try
        {
            return await neighbors.ForBatchAsync(current, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogNeighborsFailed(logger, exception, current.BusId);
            return null;
        }
    }

    private async Task<LiveBusState> ProjectAsync(
        ShiftAssignment shift,
        PositionDto[] positions,
        ShiftTripWindow?[] trips,
        int[] order,
        LiveBusState? state,
        DateTimeOffset receivedAt,
        double?[] progress,
        double?[] offRoute)
    {
        var chainFromState = state is not null && positions[order[0]].RecordedAt > state.RecordedAt;
        var last = chainFromState ? new ChainPoint(state!.TripSequence, state.ProgressM, state.RecordedAt) : (ChainPoint?)null;
        var samplesTrip = state?.TripSequence;
        IReadOnlyList<ProgressSample> samples = state?.Samples ?? [];
        var loaded = new Dictionary<Guid, ProjectedRoute?>();
        ProjectedRoute? newestRoute = null;
        double? newestAverage = null;

        foreach (var index in order)
        {
            var position = positions[index];
            var trip = trips[index]!;
            var route = await RouteAsync(shift.TenantId, trip.RouteId, loaded);
            newestRoute = route;
            newestAverage = null;
            if (route is null)
            {
                last = new ChainPoint(trip.Sequence, null, position.RecordedAt);
                continue;
            }

            var (start, previousProgress) = StartFor(last, trip, position, state is null);
            var estimate = ProgressEstimator.Estimate(
                route, position.Lat, position.Lng, position.RecordedAt, start, previousProgress, projectionOptions);
            if (estimate.Jumped)
            {
                TrackingMetrics.ProjectionJumps.Add(1);
            }

            progress[index] = estimate.ProgressM;
            offRoute[index] = estimate.OffRouteM;
            last = new ChainPoint(trip.Sequence, estimate.ProgressM, position.RecordedAt);

            if (samplesTrip != trip.Sequence)
            {
                samples = [];
                samplesTrip = trip.Sequence;
            }

            var sample = new ProgressSample(position.RecordedAt.ToUnixTimeMilliseconds(), estimate.ProgressM);
            samples = AverageSpeed.Append(samples, sample);
            newestAverage = AverageSpeed.AverageKmh(samples, sample);
        }

        var newestIndex = order[^1];
        var newestPosition = positions[newestIndex];
        var newestTrip = trips[newestIndex]!;
        return new LiveBusState
        {
            BusId = shift.BusId,
            TenantId = shift.TenantId,
            LineId = shift.LineId,
            Direction = newestTrip.Direction,
            ShiftId = shift.ShiftId,
            TripId = newestTrip.TripId,
            TripSequence = newestTrip.Sequence,
            RouteId = newestTrip.RouteId,
            RouteLengthM = newestRoute?.LengthM,
            InternalNumber = shift.InternalNumber,
            Plate = shift.Plate,
            Lat = newestPosition.Lat,
            Lng = newestPosition.Lng,
            RecordedAt = newestPosition.RecordedAt,
            SpeedKmh = newestPosition.SpeedKmh,
            Heading = newestPosition.Heading,
            ProgressM = progress[newestIndex],
            OffRouteM = offRoute[newestIndex],
            AvgSpeedKmh = newestAverage,
            Samples = newestRoute is null || samplesTrip != newestTrip.Sequence ? [] : samples,
            ReceivedAt = receivedAt,
        };
    }

    private (ProjectionStart Start, PreviousProgress? Previous) StartFor(
        ChainPoint? last,
        ShiftTripWindow trip,
        PositionDto position,
        bool withoutState)
    {
        if (last is { } point)
        {
            if (point.TripSequence == trip.Sequence && point.ProgressM is { } previousProgress)
            {
                return (ProjectionStart.Previous, new PreviousProgress(previousProgress, point.RecordedAt));
            }

            return point.TripSequence <= trip.Sequence ? (ProjectionStart.TripStart, null) : (ProjectionStart.Global, null);
        }

        return withoutState && position.RecordedAt - trip.StartedAt <= projectionOptions.TripStartGrace
            ? (ProjectionStart.TripStart, null)
            : (ProjectionStart.Global, null);
    }

    private async Task<ProjectedRoute?> RouteAsync(Guid tenantId, Guid routeId, Dictionary<Guid, ProjectedRoute?> loaded)
    {
        if (loaded.TryGetValue(routeId, out var known))
        {
            return known;
        }

        ProjectedRoute? route;
        try
        {
            route = await routes.GetAsync(tenantId, routeId, CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogRouteUnavailable(logger, exception, routeId);
            route = null;
        }

        loaded[routeId] = route;
        return route;
    }

    private void ReportUnavailable()
    {
        TrackingMetrics.LiveUnavailable.Add(1);
        var now = timeProvider.GetUtcNow().UtcTicks;
        var last = Interlocked.Read(ref _lastUnavailableLogTicks);
        if (now - last >= UnavailableLogInterval.Ticks
            && Interlocked.CompareExchange(ref _lastUnavailableLogTicks, now, last) == last)
        {
            LogLiveUnavailable(logger);
        }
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "El estado vivo (Redis) no está disponible: las posiciones se confirman sin difundirse.")]
    private static partial void LogLiveUnavailable(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudieron calcular los buses vecinos del bus {BusId}.")]
    private static partial void LogNeighborsFailed(ILogger logger, Exception exception, Guid busId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo cargar la ruta {RouteId} para proyectar posiciones.")]
    private static partial void LogRouteUnavailable(ILogger logger, Exception exception, Guid routeId);

    private readonly record struct ChainPoint(int TripSequence, double? ProgressM, DateTimeOffset RecordedAt);
}
