using FluentValidation;
using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Domain.Alerts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Alerts;

public sealed class AlertService(
    IAppDbContext db,
    ICurrentUser currentUser,
    IValidator<AlertListQuery> validator,
    TimeProvider timeProvider)
{
    public async Task<PagedResult<AlertResponse>> ListAsync(AlertListQuery query, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        await validator.ValidateAndThrowAsync(query, cancellationToken);
        var result = await AlertQueries.List(db, query).AsNoTracking().ToPagedResultAsync(page, cancellationToken);
        return new PagedResult<AlertResponse>([.. result.Items.Select(row => row.ToResponse())], result.Total, result.Page, result.PageSize);
    }

    public async Task<AlertResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await AlertQueries.Rows(db, db.Alerts.Where(a => a.Id == id)).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return row?.ToResponse();
    }

    public async Task<AlertSummaryResponse> SummaryAsync(Guid? lineId, CancellationToken cancellationToken)
    {
        if (lineId == Guid.Empty)
        {
            throw RequestErrors.Invalid("lineId", "La línea no es válida.");
        }

        var open = db.Alerts.Where(a => a.ClosedAt == null);
        if (lineId is { } line)
        {
            open = open.Where(a => a.LineId == line);
        }

        var counts = await open
            .GroupBy(a => a.Type)
            .Select(g => new { Type = g.Key, Open = g.Count(), Unacknowledged = g.Count(a => a.AcknowledgedAt == null) })
            .ToListAsync(cancellationToken);
        int Count(AlertType type) => counts.Where(c => c.Type == type).Sum(c => c.Open);
        return new AlertSummaryResponse(
            counts.Sum(c => c.Open),
            counts.Sum(c => c.Unacknowledged),
            new AlertTypeCounts(Count(AlertType.OffRoute), Count(AlertType.Stopped), Count(AlertType.NoSignal)));
    }

    public async Task<AlertResponse?> AcknowledgeAsync(Guid id, AcknowledgeAlertRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var note = Alert.NormalizeNote(request.Note);
        var userId = currentUser.UserId;
        var now = timeProvider.GetUtcNow();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var acknowledged = await db.Alerts
            .Where(a => a.Id == id && a.AcknowledgedAt == null)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(a => a.AcknowledgedByUserId, userId)
                    .SetProperty(a => a.AcknowledgedAt, now)
                    .SetProperty(a => a.Note, note)
                    .SetProperty(a => a.UpdatedAt, now),
                cancellationToken);
        if (acknowledged == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            var current = await GetAsync(id, cancellationToken);
            if (current is null)
            {
                return null;
            }

            throw new ConflictException(current.AcknowledgedByName is { } name
                ? $"Ya la atendió {name}."
                : "La alerta ya fue atendida.");
        }

        var alert = await db.Alerts.AsNoTracking()
            .Where(a => a.Id == id)
            .Select(a => new { a.Type, a.BusId, a.ShiftId, a.ClosedAt })
            .SingleAsync(cancellationToken);
        db.AuditLogs.Add(AuditTrail.ByUser(
            userId,
            AuditActions.AlertAcknowledged,
            AuditEntities.Alert,
            id,
            new { type = alert.Type.ToString(), busId = alert.BusId, shiftId = alert.ShiftId, closed = alert.ClosedAt is not null, hasNote = note is not null }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(id, cancellationToken);
    }
}
