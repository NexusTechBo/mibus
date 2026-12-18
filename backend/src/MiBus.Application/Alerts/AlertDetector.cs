using MiBus.Application.Persistence;
using MiBus.Application.Tenancy;
using MiBus.Application.Tracking.History;
using MiBus.Application.Tracking.Live;
using MiBus.Domain;
using MiBus.Domain.Alerts;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MiBus.Application.Alerts;

public sealed record AlertDetectionSummary(int Opened, int Closed, bool Skipped);

public sealed partial class AlertDetector(
    IAppDbContext db,
    IAlertStore store,
    IPositionHistory history,
    ILiveBusStore liveBuses,
    ILiveSignals signals,
    ITenantContext tenant,
    AlertDetectionOptions options,
    TimeProvider timeProvider,
    ILogger<AlertDetector> logger)
{
    public async Task<AlertDetectionSummary> RunAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.TenantId ?? throw new InvalidOperationException("La detección de alertas necesita una central.");
        var now = timeProvider.GetUtcNow();
        var closed = await CloseEndedShiftsAsync(now, cancellationToken);

        var behind = await signals.IsHistoryBehindAsync(cancellationToken);
        if (!behind.IsAvailable || behind.Value)
        {
            return Skip(closed, behind.IsAvailable ? "el historial de posiciones está atrasado" : "Redis no está disponible");
        }

        var shifts = await ActiveShiftsAsync(cancellationToken);
        if (shifts.Count == 0)
        {
            return new AlertDetectionSummary(0, closed, Skipped: false);
        }

        var live = await liveBuses.GetTenantAsync(tenantId, cancellationToken);
        var seen = await signals.LastSeenAsync([.. shifts.Select(s => s.ShiftId)], cancellationToken);
        if (!live.IsAvailable || !seen.IsAvailable)
        {
            return Skip(closed, "Redis no está disponible");
        }

        var thresholds = await AlertSettingsQueries.EffectiveAsync(db, cancellationToken);
        var open = await OpenAlertsAsync(cancellationToken);
        var liveByShift = live.Value
            .GroupBy(state => state.ShiftId)
            .ToDictionary(group => group.Key, group => group.MaxBy(state => state.RecordedAt)!);
        var window = new[] { thresholds.OffRouteDuration, thresholds.StoppedDuration, options.ResolveAfter }.Max()
            + AlertDetectionOptions.WindowMargin;
        var conditions = await history.RecentTripConditionsAsync(
            new TripConditionQuery(
                [.. shifts.Where(shift => IsCandidate(shift, open, liveByShift, thresholds)).Select(shift => shift.TripId!.Value)],
                now - window,
                now + AlertDetectionOptions.FutureSkew,
                thresholds.OffRouteM,
                AlertRules.StoppedToleranceM),
            cancellationToken);
        var lastSignals = await LastSignalsAsync(shifts, seen.Value, open, thresholds, now, cancellationToken);

        var openings = new List<PendingAlert>();
        foreach (var shift in shifts)
        {
            var trip = shift.TripId is { } tripId ? conditions.GetValueOrDefault(tripId) : null;
            var state = liveByShift.GetValueOrDefault(shift.ShiftId);
            closed += await EvaluateOffRouteAsync(shift, trip, state, open, thresholds, openings, now, cancellationToken);
            closed += await EvaluateStoppedAsync(shift, trip, state, open, thresholds, openings, now, cancellationToken);
            closed += await EvaluateNoSignalAsync(shift, state, open, lastSignals.GetValueOrDefault(shift.ShiftId), thresholds, openings, now, cancellationToken);
        }

        var opened = await OpenAsync(openings, now, cancellationToken);
        return new AlertDetectionSummary(opened, closed, Skipped: false);
    }

    private static bool IsCandidate(
        ActiveShift shift,
        IReadOnlyDictionary<(Guid, AlertType), OpenAlert> open,
        IReadOnlyDictionary<Guid, LiveBusState> liveByShift,
        AlertThresholds thresholds)
    {
        if (shift.TripId is null)
        {
            return false;
        }

        if (open.ContainsKey((shift.ShiftId, AlertType.OffRoute)) || open.ContainsKey((shift.ShiftId, AlertType.Stopped)))
        {
            return true;
        }

        return liveByShift.TryGetValue(shift.ShiftId, out var state)
            && state.TripId == shift.TripId
            && (AlertRules.MaybeOffRoute(state.OffRouteM, thresholds)
                || AlertRules.MaybeStopped(
                    state.AvgSpeedKmh,
                    state.SpeedKmh,
                    state.ProgressM,
                    state.OffRouteM,
                    shift.RouteLengthM ?? state.RouteLengthM,
                    thresholds));
    }

    private async Task<int> EvaluateOffRouteAsync(
        ActiveShift shift,
        TripConditions? trip,
        LiveBusState? state,
        IReadOnlyDictionary<(Guid, AlertType), OpenAlert> open,
        AlertThresholds thresholds,
        List<PendingAlert> openings,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (open.TryGetValue((shift.ShiftId, AlertType.OffRoute), out var alert))
        {
            if (shift.TripId is null || AlertRules.OffRouteResolved(trip, thresholds, options.ResolveAfter))
            {
                return await CloseAsync(alert, AlertCloseReason.Resolved, now, cancellationToken) ? 1 : 0;
            }

            if (trip is { PeakOffRouteM: { } peak } && trip.TripId == alert.TripId && peak > (alert.PeakOffRouteM ?? 0))
            {
                await RaisePeakAsync(alert, peak, now, cancellationToken);
            }

            return 0;
        }

        if (AlertRules.OffRouteSince(trip, thresholds) is { } since)
        {
            openings.Add(new PendingAlert(shift, AlertType.OffRoute, since, trip!.LastProgressM, trip.PeakOffRouteM, null, state));
        }

        return 0;
    }

    private async Task<int> EvaluateStoppedAsync(
        ActiveShift shift,
        TripConditions? trip,
        LiveBusState? state,
        IReadOnlyDictionary<(Guid, AlertType), OpenAlert> open,
        AlertThresholds thresholds,
        List<PendingAlert> openings,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (open.TryGetValue((shift.ShiftId, AlertType.Stopped), out var alert))
        {
            return AlertRules.StoppedResolved(alert.TripId, alert.StoppedProgressM, shift.TripId, trip, thresholds, shift.RouteLengthM)
                && await CloseAsync(alert, AlertCloseReason.Resolved, now, cancellationToken)
                    ? 1
                    : 0;
        }

        if (AlertRules.StoppedSince(trip, thresholds, shift.RouteLengthM) is { } since)
        {
            openings.Add(new PendingAlert(shift, AlertType.Stopped, since, trip!.LastProgressM, null, trip.LastProgressM, state));
        }

        return 0;
    }

    private async Task<int> EvaluateNoSignalAsync(
        ActiveShift shift,
        LiveBusState? state,
        IReadOnlyDictionary<(Guid, AlertType), OpenAlert> open,
        DateTimeOffset? lastSignal,
        AlertThresholds thresholds,
        List<PendingAlert> openings,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (open.TryGetValue((shift.ShiftId, AlertType.NoSignal), out var alert))
        {
            return AlertRules.NoSignalResolved(alert.StartedAt, lastSignal)
                && await CloseAsync(alert, AlertCloseReason.Resolved, now, cancellationToken)
                    ? 1
                    : 0;
        }

        if (AlertRules.NoSignalSince(shift.StartedAt, lastSignal, thresholds, now) is { } since)
        {
            var progress = state is { ProgressM: { } p } && state.TripId == shift.TripId ? (int?)(int)Math.Round(p) : null;
            openings.Add(new PendingAlert(shift, AlertType.NoSignal, since, progress, null, null, state));
        }

        return 0;
    }

    private async Task<int> CloseEndedShiftsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var ended = await db.Alerts.AsNoTracking()
            .Where(a => a.ClosedAt == null && !db.Shifts.Any(s => s.Id == a.ShiftId && s.Status == ShiftStatus.Active))
            .Select(a => new OpenAlert(a.Id, a.ShiftId, a.TripId, a.Type, a.StartedAt, a.PeakOffRouteM, a.StoppedProgressM))
            .ToListAsync(cancellationToken);
        var closed = 0;
        foreach (var alert in ended)
        {
            if (await CloseAsync(alert, AlertCloseReason.ShiftEnded, now, cancellationToken))
            {
                closed++;
            }
        }

        return closed;
    }

    private Task<List<ActiveShift>> ActiveShiftsAsync(CancellationToken cancellationToken) =>
        (from shift in db.Shifts.AsNoTracking()
         where shift.Status == ShiftStatus.Active
         from trip in db.Trips.Where(t => t.ShiftId == shift.Id && t.EndedAt == null).DefaultIfEmpty()
         from route in db.Routes.Where(r => trip != null && r.Id == trip.RouteId).DefaultIfEmpty()
         select new ActiveShift(
             shift.Id,
             shift.LineId,
             shift.BusId,
             shift.DriverId,
             shift.StartedAt,
             trip != null ? trip.Id : null,
             trip != null ? trip.Direction : null,
             trip != null ? trip.RouteId : null,
             route != null ? route.LengthM : null))
        .ToListAsync(cancellationToken);

    private async Task<Dictionary<(Guid, AlertType), OpenAlert>> OpenAlertsAsync(CancellationToken cancellationToken)
    {
        var open = await db.Alerts.AsNoTracking()
            .Where(a => a.ClosedAt == null)
            .Select(a => new OpenAlert(a.Id, a.ShiftId, a.TripId, a.Type, a.StartedAt, a.PeakOffRouteM, a.StoppedProgressM))
            .ToListAsync(cancellationToken);
        return open.ToDictionary(alert => (alert.ShiftId, alert.Type));
    }

    private async Task<Dictionary<Guid, DateTimeOffset>> LastSignalsAsync(
        IReadOnlyList<ActiveShift> shifts,
        IReadOnlyDictionary<Guid, DateTimeOffset> seen,
        IReadOnlyDictionary<(Guid, AlertType), OpenAlert> open,
        AlertThresholds thresholds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var signals = new Dictionary<Guid, DateTimeOffset>(seen);
        var staleBefore = now - thresholds.NoSignalDuration;
        var stale = shifts.Where(shift => IsStale(signals, shift, staleBefore)).ToList();
        if (stale.Count == 0)
        {
            return signals;
        }

        await MergeActivityAsync(
            signals,
            [.. stale.Select(shift => shift.ShiftId)],
            staleBefore - AlertDetectionOptions.WindowMargin,
            cancellationToken);

        var silent = stale
            .Where(shift => IsStale(signals, shift, staleBefore) && !open.ContainsKey((shift.ShiftId, AlertType.NoSignal)))
            .ToList();
        if (silent.Count > 0)
        {
            await MergeActivityAsync(
                signals,
                [.. silent.Select(shift => shift.ShiftId)],
                silent.Min(shift => shift.StartedAt),
                cancellationToken);
        }

        return signals;
    }

    private static bool IsStale(Dictionary<Guid, DateTimeOffset> signals, ActiveShift shift, DateTimeOffset staleBefore) =>
        !signals.TryGetValue(shift.ShiftId, out var at) || at < staleBefore;

    private async Task MergeActivityAsync(
        Dictionary<Guid, DateTimeOffset> signals,
        IReadOnlyCollection<Guid> shiftIds,
        DateTimeOffset since,
        CancellationToken cancellationToken)
    {
        var activity = await history.LastActivityAsync(shiftIds, since, cancellationToken);
        foreach (var (shiftId, last) in activity)
        {
            if (!signals.TryGetValue(shiftId, out var at) || last.LastReceivedAt > at)
            {
                signals[shiftId] = last.LastReceivedAt;
            }
        }
    }

    private async Task<int> OpenAsync(IReadOnlyList<PendingAlert> openings, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (openings.Count == 0)
        {
            return 0;
        }

        var routeIds = openings
            .Where(pending => pending.ProgressM is not null && pending.Shift.RouteId is not null)
            .Select(pending => pending.Shift.RouteId!.Value)
            .Distinct()
            .ToList();
        var landmarks = routeIds.Count == 0
            ? []
            : await db.Routes.AsNoTracking()
                .Where(r => routeIds.Contains(r.Id))
                .SelectMany(r => r.Landmarks.Select(l => new Landmark(l.RouteId, l.Name, l.ProgressM)))
                .ToListAsync(cancellationToken);
        var byRoute = landmarks.ToLookup(landmark => landmark.RouteId);

        var opened = 0;
        foreach (var pending in openings)
        {
            var shift = pending.Shift;
            var state = pending.State is { } live && live.TripId == shift.TripId ? live : null;
            var landmark = pending.ProgressM is { } progress && shift.RouteId is { } routeId
                ? byRoute[routeId]
                    .OrderBy(l => Math.Abs(l.ProgressM - progress))
                    .ThenBy(l => l.Name, StringComparer.Ordinal)
                    .FirstOrDefault()?.Name
                : null;
            var alert = Alert.Open(
                new AlertOpening(
                    pending.Type,
                    shift.LineId,
                    shift.BusId,
                    shift.DriverId,
                    shift.ShiftId,
                    shift.TripId,
                    shift.Direction,
                    pending.StartedAt,
                    pending.PeakOffRouteM,
                    pending.StoppedProgressM,
                    landmark,
                    state?.Lat,
                    state?.Lng),
                now);
            if (await store.TryOpenAsync(alert, cancellationToken))
            {
                opened++;
                AlertMetrics.Opened.Add(1, new KeyValuePair<string, object?>("type", alert.Type.ToString()));
                LogOpened(logger, alert.Type, shift.BusId, shift.ShiftId, alert.StartedAt);
            }
        }

        return opened;
    }

    private async Task<bool> CloseAsync(OpenAlert alert, AlertCloseReason reason, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var closed = await db.Alerts
            .Where(a => a.Id == alert.Id && a.ClosedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(a => a.ClosedAt, a => a.OpenedAt > now ? a.OpenedAt : now)
                    .SetProperty(a => a.CloseReason, reason)
                    .SetProperty(a => a.UpdatedAt, now),
                cancellationToken) == 1;
        if (closed)
        {
            AlertMetrics.Closed.Add(
                1,
                new KeyValuePair<string, object?>("type", alert.Type.ToString()),
                new KeyValuePair<string, object?>("reason", reason.ToString()));
            LogClosed(logger, alert.Type, alert.ShiftId, reason);
        }

        return closed;
    }

    private Task<int> RaisePeakAsync(OpenAlert alert, int peak, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Alerts
            .Where(a => a.Id == alert.Id && a.ClosedAt == null && (a.PeakOffRouteM == null || a.PeakOffRouteM < peak))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(a => a.PeakOffRouteM, peak)
                    .SetProperty(a => a.UpdatedAt, now),
                cancellationToken);

    private AlertDetectionSummary Skip(int closed, string reason)
    {
        AlertMetrics.Skipped.Add(1);
        LogSkipped(logger, reason);
        return new AlertDetectionSummary(0, closed, Skipped: true);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Alerta {Type} abierta para el bus {BusId} (turno {ShiftId}) desde {StartedAt}.")]
    private static partial void LogOpened(ILogger logger, AlertType type, Guid busId, Guid shiftId, DateTimeOffset startedAt);

    [LoggerMessage(Level = LogLevel.Information, Message = "Alerta {Type} del turno {ShiftId} cerrada ({Reason}).")]
    private static partial void LogClosed(ILogger logger, AlertType type, Guid shiftId, AlertCloseReason reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se evalúan las condiciones de alertas: {Reason}. Las alertas abiertas siguen igual hasta la próxima pasada.")]
    private static partial void LogSkipped(ILogger logger, string reason);

    private sealed record ActiveShift(
        Guid ShiftId,
        Guid LineId,
        Guid BusId,
        Guid DriverId,
        DateTimeOffset StartedAt,
        Guid? TripId,
        Direction? Direction,
        Guid? RouteId,
        int? RouteLengthM);

    private sealed record OpenAlert(
        Guid Id,
        Guid ShiftId,
        Guid? TripId,
        AlertType Type,
        DateTimeOffset StartedAt,
        int? PeakOffRouteM,
        int? StoppedProgressM);

    private sealed record PendingAlert(
        ActiveShift Shift,
        AlertType Type,
        DateTimeOffset StartedAt,
        int? ProgressM,
        int? PeakOffRouteM,
        int? StoppedProgressM,
        LiveBusState? State);

    private sealed record Landmark(Guid RouteId, string Name, int ProgressM);
}
