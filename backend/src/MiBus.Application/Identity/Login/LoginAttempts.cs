using MiBus.Application.Platform;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Identity.Login;

public sealed class LoginAttempts(
    IPlatformDbContext db,
    AuthAudit audit,
    LoginPolicyOptions policy,
    TimeProvider timeProvider)
{
    public async Task RegisterUserFailureAsync(Guid userId, Guid? tenantId, CancellationToken cancellationToken)
    {
        var (now, until, max) = Window();
        var ownsTransaction = db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        await db.Users
            .Where(u => u.Id == userId)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(u => u.FailedLoginCount, u => u.FailedLoginCount + 1 >= max ? 0 : u.FailedLoginCount + 1)
                    .SetProperty(u => u.LockoutUntil, u => u.FailedLoginCount + 1 >= max ? until : u.LockoutUntil)
                    .SetProperty(u => u.UpdatedAt, now),
                cancellationToken);

        var state = await db.Users
            .Where(u => u.Id == userId)
            .Select(u => new { u.FailedLoginCount, u.LockoutUntil })
            .SingleOrDefaultAsync(cancellationToken);
        if (state is { FailedLoginCount: 0 } && state.LockoutUntil == until)
        {
            audit.BySystem(AuthAuditActions.UserLockedOut, AuthAudit.UserEntity, userId, tenantId, new { lockoutUntil = until });
            await db.SaveChangesAsync(cancellationToken);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
    }

    public async Task RegisterDriverFailureAsync(Guid driverId, Guid tenantId, CancellationToken cancellationToken)
    {
        var (now, until, max) = Window();
        var ownsTransaction = db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        await db.Drivers
            .Where(d => d.Id == driverId)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(d => d.FailedLoginCount, d => d.FailedLoginCount + 1 >= max ? 0 : d.FailedLoginCount + 1)
                    .SetProperty(d => d.LockoutUntil, d => d.FailedLoginCount + 1 >= max ? until : d.LockoutUntil)
                    .SetProperty(d => d.UpdatedAt, now),
                cancellationToken);

        var state = await db.Drivers
            .Where(d => d.Id == driverId)
            .Select(d => new { d.FailedLoginCount, d.LockoutUntil })
            .SingleOrDefaultAsync(cancellationToken);
        if (state is { FailedLoginCount: 0 } && state.LockoutUntil == until)
        {
            audit.BySystem(AuthAuditActions.DriverLockedOut, AuthAudit.DriverEntity, driverId, tenantId, new { lockoutUntil = until });
            await db.SaveChangesAsync(cancellationToken);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
    }

    public async Task<bool> TryCompleteUserSignInAsync(Guid userId, CancellationToken cancellationToken)
    {
        DateTimeOffset? now = Truncate(timeProvider.GetUtcNow());
        DateTimeOffset? cleared = null;
        var updated = await db.Users
            .Where(u => u.Id == userId && (u.LockoutUntil == null || u.LockoutUntil <= now))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(u => u.FailedLoginCount, 0)
                    .SetProperty(u => u.LockoutUntil, cleared)
                    .SetProperty(u => u.LastLoginAt, now)
                    .SetProperty(u => u.UpdatedAt, now!.Value),
                cancellationToken);
        return updated == 1;
    }

    public async Task<bool> TryCompleteDriverSignInAsync(Guid driverId, CancellationToken cancellationToken)
    {
        DateTimeOffset? now = Truncate(timeProvider.GetUtcNow());
        DateTimeOffset? cleared = null;
        var updated = await db.Drivers
            .Where(d => d.Id == driverId && (d.LockoutUntil == null || d.LockoutUntil <= now))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(d => d.FailedLoginCount, 0)
                    .SetProperty(d => d.LockoutUntil, cleared)
                    .SetProperty(d => d.LastLoginAt, now)
                    .SetProperty(d => d.UpdatedAt, now!.Value),
                cancellationToken);
        return updated == 1;
    }

    private (DateTimeOffset Now, DateTimeOffset? Until, int Max) Window()
    {
        var now = Truncate(timeProvider.GetUtcNow());
        return (now, now + policy.LockoutDuration, policy.MaxFailedAttempts);
    }

    private static DateTimeOffset Truncate(DateTimeOffset value) =>
        new(value.UtcTicks - (value.UtcTicks % 10), TimeSpan.Zero);
}
