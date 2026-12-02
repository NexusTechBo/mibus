using MiBus.Application.Platform;
using MiBus.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Identity.Login;

public sealed record UsableRefreshToken(RefreshToken Token, RefreshTokenUse Use);

public sealed class RefreshTokenService(
    IPlatformDbContext db,
    AuthAudit audit,
    LoginPolicyOptions policy,
    TimeProvider timeProvider)
{
    public IssuedToken StartFamily(
        TokenSubjectType subjectType,
        Guid subjectId,
        Guid? tenantId,
        string? deviceId,
        string securityStamp)
    {
        var raw = OpaqueToken.New();
        var (sliding, absolute) = Lifetimes(subjectType);
        var token = RefreshToken.StartFamily(
            subjectType, subjectId, tenantId, deviceId, securityStamp, OpaqueToken.Hash(raw), timeProvider.GetUtcNow(), sliding, absolute);
        db.RefreshTokens.Add(token);
        return new IssuedToken(raw, token.ExpiresAt);
    }

    public async Task<UsableRefreshToken?> FindUsableAsync(
        string? rawToken,
        TokenSubjectType subjectType,
        string? deviceId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return null;
        }

        var hash = OpaqueToken.Hash(rawToken);
        var token = await db.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken);
        if (token is null || token.SubjectType != subjectType)
        {
            return null;
        }

        var use = token.ClassifyUse(timeProvider.GetUtcNow(), deviceId, policy.DriverRefreshGracePeriod);
        switch (use)
        {
            case RefreshTokenUse.Active or RefreshTokenUse.ReplayedWithinGrace:
                return new UsableRefreshToken(token, use);
            case RefreshTokenUse.Replayed:
                await RevokeFamilyAfterReplayAsync(token, cancellationToken);
                return null;
            case RefreshTokenUse.Revoked:
                await RevokeFamilyAsync(token.FamilyId, cancellationToken);
                return null;
            default:
                return null;
        }
    }

    public async Task<IssuedToken?> RotateAsync(UsableRefreshToken presented, CancellationToken cancellationToken)
    {
        var current = presented.Token;
        var now = timeProvider.GetUtcNow();
        var raw = OpaqueToken.New();
        var successor = current.Successor(OpaqueToken.Hash(raw), now, Lifetimes(current.SubjectType).Sliding);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var claimed = presented.Use == RefreshTokenUse.Active
            ? await ClaimActiveAsync(current, successor.Id, now, cancellationToken)
            : await ClaimWithinGraceAsync(current, successor.Id, now, cancellationToken);

        if (!claimed)
        {
            await transaction.RollbackAsync(cancellationToken);
            await RevokeFamilyAfterReplayAsync(current, cancellationToken);
            return null;
        }

        db.RefreshTokens.Add(successor);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new IssuedToken(raw, successor.ExpiresAt);
    }

    public Task<int> RevokeFamilyAsync(Guid familyId, CancellationToken cancellationToken)
    {
        DateTimeOffset? now = timeProvider.GetUtcNow();
        return db.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    public Task<int> RevokeAllForSubjectAsync(TokenSubjectType subjectType, Guid subjectId, CancellationToken cancellationToken)
    {
        DateTimeOffset? now = timeProvider.GetUtcNow();
        return db.RefreshTokens
            .Where(t => t.SubjectType == subjectType && t.SubjectId == subjectId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), cancellationToken);
    }

    private async Task<bool> ClaimActiveAsync(RefreshToken current, Guid successorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        DateTimeOffset? rotatedAt = now;
        Guid? replacedBy = successorId;
        var updated = await db.RefreshTokens
            .Where(t => t.Id == current.Id && t.RotatedAt == null && t.RevokedAt == null)
            .ExecuteUpdateAsync(
                s => s.SetProperty(t => t.RotatedAt, rotatedAt).SetProperty(t => t.ReplacedById, replacedBy),
                cancellationToken);
        return updated == 1;
    }

    private async Task<bool> ClaimWithinGraceAsync(RefreshToken current, Guid successorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (current.ReplacedById is not { } replacedById)
        {
            return false;
        }

        DateTimeOffset? revokedAt = now;
        var superseded = await db.RefreshTokens
            .Where(t => t.Id == replacedById && t.FamilyId == current.FamilyId && t.RotatedAt == null && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, revokedAt), cancellationToken);
        if (superseded != 1)
        {
            return false;
        }

        Guid? replacedBy = successorId;
        var relinked = await db.RefreshTokens
            .Where(t => t.Id == current.Id && t.ReplacedById == replacedById && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReplacedById, replacedBy), cancellationToken);
        return relinked == 1;
    }

    private async Task RevokeFamilyAfterReplayAsync(RefreshToken token, CancellationToken cancellationToken)
    {
        var revoked = await RevokeFamilyAsync(token.FamilyId, cancellationToken);
        if (revoked == 0)
        {
            return;
        }

        audit.BySystem(
            AuthAuditActions.RefreshTokenReplayDetected,
            AuthAudit.RefreshTokenFamilyEntity,
            token.FamilyId,
            token.TenantId,
            new { subjectType = token.SubjectType.ToString(), subjectId = token.SubjectId, revokedTokens = revoked });
        await db.SaveChangesAsync(cancellationToken);
    }

    private (TimeSpan Sliding, TimeSpan Absolute) Lifetimes(TokenSubjectType subjectType) => subjectType switch
    {
        TokenSubjectType.User => (policy.PanelRefreshSlidingLifetime, policy.PanelRefreshAbsoluteLifetime),
        TokenSubjectType.Driver => (policy.DriverRefreshSlidingLifetime, policy.DriverRefreshAbsoluteLifetime),
        _ => throw new ArgumentOutOfRangeException(nameof(subjectType), subjectType, null),
    };
}
