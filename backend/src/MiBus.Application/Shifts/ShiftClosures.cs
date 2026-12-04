using System.Linq.Expressions;
using MiBus.Application.Auditing;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Shifts;

public sealed class ShiftClosures(IAppDbContext db, ICurrentUser currentUser, TimeProvider timeProvider)
{
    public const string DriverSuspendedNote = "Chofer suspendido por la central.";
    public const string BusInWorkshopNote = "Bus enviado a taller.";
    public const string BusRetiredNote = "Bus dado de baja.";

    public Task<Shift?> ForceCloseForDriverAsync(Guid driverId, string note, CancellationToken cancellationToken) =>
        ForceCloseActiveAsync(s => s.DriverId == driverId, note, cancellationToken);

    public Task<Shift?> ForceCloseForBusAsync(Guid busId, string note, CancellationToken cancellationToken) =>
        ForceCloseActiveAsync(s => s.BusId == busId, note, cancellationToken);

    public void ForceClose(Shift shift, string? note)
    {
        ArgumentNullException.ThrowIfNull(shift);
        if (!shift.IsActive)
        {
            throw ShiftRuleException.ShiftClosed();
        }

        var actor = currentUser.UserId;
        shift.ForceClose(timeProvider.GetUtcNow(), actor, note);
        db.AuditLogs.Add(AuditTrail.ByUser(
            actor,
            AuditActions.ShiftForceClosed,
            AuditEntities.Shift,
            shift.Id,
            new { busId = shift.BusId, driverId = shift.DriverId, note = shift.CloseNote }));
    }

    private async Task<Shift?> ForceCloseActiveAsync(
        Expression<Func<Shift, bool>> owner,
        string note,
        CancellationToken cancellationToken)
    {
        var shift = await db.Shifts
            .Include(s => s.Trips)
            .Where(s => s.Status == ShiftStatus.Active)
            .SingleOrDefaultAsync(owner, cancellationToken);
        if (shift is not null)
        {
            ForceClose(shift, note);
        }

        return shift;
    }
}
