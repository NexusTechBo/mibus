using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Persistence;
using MiBus.Application.Tracking.History;
using MiBus.Application.Tracking.Live;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MiBus.Application.Shifts;

public sealed class ShiftAutoCloseOptions
{
    public const string Section = "Worker:Shifts";

    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(5);

    public TimeSpan InactivityTimeout { get; set; } = TimeSpan.FromHours(1);

    public TimeOnly DailyCutoffLocal { get; set; } = new(3, 0);

    public bool IsValid => Interval > TimeSpan.Zero && InactivityTimeout >= TimeSpan.FromMinutes(1);
}

public sealed record ShiftAutoCloseSummary(int Inactivity, int DailyCutoff, bool InactivitySkipped = false);

public sealed partial class ShiftAutoCloser(
    IAppDbContext db,
    IPositionHistory history,
    ILiveSignals signals,
    IShiftClosurePublisher publisher,
    ShiftAutoCloseOptions options,
    TimeProvider timeProvider,
    ILogger<ShiftAutoCloser> logger)
{
    public static readonly TimeSpan RecentHistory = TimeSpan.FromDays(1);

    public async Task<ShiftAutoCloseSummary> RunAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var dailyCutoff = await CloseStartedBeforeCutAsync(BoliviaTime.LastOccurrence(now, options.DailyCutoffLocal), cancellationToken);
        var inactivity = await CloseInactiveAsync(now, cancellationToken);
        return new ShiftAutoCloseSummary(inactivity ?? 0, dailyCutoff, inactivity is null);
    }

    private async Task<int> CloseStartedBeforeCutAsync(DateTimeOffset lastCut, CancellationToken cancellationToken)
    {
        var ids = await db.Shifts.AsNoTracking()
            .Where(s => s.Status == ShiftStatus.Active && s.StartedAt < lastCut)
            .OrderBy(s => s.StartedAt)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return 0;
        }

        var activity = await history.LastActivityAsync(ids, lastCut - RecentHistory, cancellationToken);
        var note = $"Cerrado automáticamente por el corte diario de las {options.DailyCutoffLocal:HH\\:mm}.";
        var closed = 0;
        foreach (var id in ids)
        {
            DateTimeOffset? lastPosition = activity.TryGetValue(id, out var last) ? last.LastRecordedAt : null;
            if (await CloseAsync(id, lastCut, ShiftAutoCloseReason.DailyCutoff, note, lastPosition, stillEligible: null, cancellationToken))
            {
                closed++;
            }
        }

        return closed;
    }

    private async Task<int?> CloseInactiveAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var behind = await signals.IsHistoryBehindAsync(cancellationToken);
        if (!behind.IsAvailable || behind.Value)
        {
            LogInactivitySkipped(logger, behind.IsAvailable ? "el historial de posiciones está atrasado" : "Redis no está disponible");
            return null;
        }

        var threshold = now - options.InactivityTimeout;
        var candidates = await db.Shifts.AsNoTracking()
            .Where(s => s.Status == ShiftStatus.Active && s.StartedAt < threshold)
            .OrderBy(s => s.StartedAt)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);
        if (candidates.Count == 0)
        {
            return 0;
        }

        var seen = await signals.LastSeenAsync(candidates, cancellationToken);
        if (!seen.IsAvailable)
        {
            LogInactivitySkipped(logger, "Redis no está disponible");
            return null;
        }

        var activity = await history.LastActivityAsync(candidates, now - RecentHistory, cancellationToken);
        var note = $"Cerrado automáticamente: sin posiciones durante {(int)options.InactivityTimeout.TotalMinutes} min.";
        var closed = 0;
        foreach (var id in candidates)
        {
            if (IsAlive(id, seen.Value, activity, threshold))
            {
                continue;
            }

            DateTimeOffset? lastPosition = activity.TryGetValue(id, out var last) ? last.LastRecordedAt : null;
            if (await CloseAsync(
                    id,
                    lastPosition,
                    ShiftAutoCloseReason.Inactivity,
                    note,
                    lastPosition,
                    () => StillInactiveAsync(id, threshold, cancellationToken),
                    cancellationToken))
            {
                closed++;
            }
        }

        return closed;
    }

    private async Task<bool> StillInactiveAsync(Guid shiftId, DateTimeOffset threshold, CancellationToken cancellationToken)
    {
        var behind = await signals.IsHistoryBehindAsync(cancellationToken);
        var seen = await signals.LastSeenAsync([shiftId], cancellationToken);
        if (!behind.IsAvailable || behind.Value || !seen.IsAvailable)
        {
            return false;
        }

        var activity = await history.LastActivityAsync([shiftId], threshold - RecentHistory, cancellationToken);
        return !IsAlive(shiftId, seen.Value, activity, threshold);
    }

    private static bool IsAlive(
        Guid shiftId,
        IReadOnlyDictionary<Guid, DateTimeOffset> seen,
        IReadOnlyDictionary<Guid, ShiftActivity> activity,
        DateTimeOffset threshold) =>
        (seen.TryGetValue(shiftId, out var lastSeen) && lastSeen >= threshold)
        || (activity.TryGetValue(shiftId, out var last) && last.LastReceivedAt >= threshold);

    private static DateTimeOffset EndOf(Shift shift, DateTimeOffset? candidate)
    {
        var lastTrip = shift.Trips.Select(trip => trip.EndedAt ?? trip.StartedAt).DefaultIfEmpty(shift.StartedAt).Max();
        var end = candidate ?? shift.StartedAt;
        return end > lastTrip ? end : lastTrip;
    }

    private async Task<bool> CloseAsync(
        Guid shiftId,
        DateTimeOffset? endedAt,
        ShiftAutoCloseReason reason,
        string note,
        DateTimeOffset? lastPositionAt,
        Func<Task<bool>>? stillEligible,
        CancellationToken cancellationToken)
    {
        var shift = await db.Shifts
            .Include(s => s.Trips)
            .SingleOrDefaultAsync(s => s.Id == shiftId && s.Status == ShiftStatus.Active, cancellationToken);
        if (shift is null)
        {
            return false;
        }

        if (stillEligible is not null && !await stillEligible())
        {
            Detach(shift, audit: null);
            return false;
        }

        if (!shift.AutoClose(EndOf(shift, endedAt), note))
        {
            return false;
        }

        var audit = AuditTrail.BySystem(
            AuditActions.ShiftAutoClosed,
            AuditEntities.Shift,
            shift.Id,
            new { busId = shift.BusId, driverId = shift.DriverId, reason = reason.ToString(), lastPositionAt });
        db.AuditLogs.Add(audit);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            Detach(shift, audit);
            LogSkipped(logger, exception, shiftId);
            return false;
        }

        try
        {
            await publisher.ShiftAutoClosedAsync(shift, reason);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogPublishFailed(logger, exception, shiftId);
        }

        LogClosed(logger, shiftId, reason, shift.EndedAt);
        return true;
    }

    private void Detach(Shift shift, object? audit)
    {
        if (audit is not null)
        {
            db.Entry(audit).State = EntityState.Detached;
        }

        foreach (var trip in shift.Trips)
        {
            db.Entry(trip).State = EntityState.Detached;
        }

        db.Entry(shift).State = EntityState.Detached;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Turno {ShiftId} cerrado automáticamente ({Reason}) con fin {EndedAt}.")]
    private static partial void LogClosed(ILogger logger, Guid shiftId, ShiftAutoCloseReason reason, DateTimeOffset? endedAt);

    [LoggerMessage(Level = LogLevel.Information, Message = "El turno {ShiftId} cambió mientras se cerraba automáticamente; se omite.")]
    private static partial void LogSkipped(ILogger logger, Exception exception, Guid shiftId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo avisar el cierre automático del turno {ShiftId} al estado vivo.")]
    private static partial void LogPublishFailed(ILogger logger, Exception exception, Guid shiftId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se cierran turnos por inactividad: {Reason}.")]
    private static partial void LogInactivitySkipped(ILogger logger, string reason);
}
