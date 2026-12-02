using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Identity;
using MiBus.Application.Identity.Users;
using MiBus.Application.Tenancy;
using MiBus.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Platform;

public sealed class TenantUserAccessService(
    IPlatformDbContext db,
    ITenantContext tenantContext,
    IPasswordHasher passwordHasher,
    ICurrentUser currentUser)
{
    public const string SelfResetMessage = "No puede restablecer su propio acceso. Use la opción para cambiar su contraseña.";

    public async Task<TemporaryPasswordResponse?> ResetAccessAsync(Guid userId, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId
            ?? throw new InvalidOperationException("Restablecer el acceso requiere una central resuelta.");
        var user = await db.Users.SingleOrDefaultAsync(
            u => u.Id == userId && u.TenantId == tenantId && u.Role != UserRole.PlatformAdmin,
            cancellationToken);
        if (user is null)
        {
            return null;
        }

        if (user.Id == currentUser.UserId)
        {
            throw new ConflictException(SelfResetMessage);
        }

        var temporaryPassword = TemporaryPassword.Generate();
        user.ResetAccess(passwordHasher.Hash(temporaryPassword));
        var recoveryCodes = await db.UserRecoveryCodes.Where(c => c.UserId == user.Id).ToListAsync(cancellationToken);
        db.UserRecoveryCodes.RemoveRange(recoveryCodes);
        db.AuditLogs.Add(AuditTrail.ByUser(
            currentUser.UserId,
            AuditActions.UserAccessReset,
            AuditEntities.User,
            user.Id,
            new { removedRecoveryCodes = recoveryCodes.Count },
            tenantId));
        await db.SaveChangesAsync(cancellationToken);
        return new TemporaryPasswordResponse(temporaryPassword);
    }
}
