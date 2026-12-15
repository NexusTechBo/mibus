using MiBus.Application.Identity.Login.Contracts;
using MiBus.Application.Platform;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Identity.Login;

public sealed class PanelSessionService(
    IPlatformDbContext db,
    PanelAccounts accounts,
    RefreshTokenService refreshTokens,
    IPasswordHasher passwordHasher,
    AuthAudit audit)
{
    public async Task<AuthResult<PanelSession>> RefreshAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        var lookup = await refreshTokens.FindUsableAsync(refreshToken, TokenSubjectType.User, null, cancellationToken);
        if (lookup.Error is { } lookupError)
        {
            return lookupError;
        }

        var presented = lookup.Value!;

        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == presented.Token.SubjectId, cancellationToken);
        var tenant = user is null ? null : await accounts.FindTenantAsync(user.TenantId, cancellationToken);
        if (user is null
            || user.Status != UserStatus.Active
            || !string.Equals(user.SecurityStamp, presented.Token.SecurityStamp, StringComparison.Ordinal)
            || tenant?.Status == TenantStatus.Suspended)
        {
            await refreshTokens.RevokeFamilyAsync(presented.Token.FamilyId, cancellationToken);
            return AuthError.InvalidRefreshToken;
        }

        var rotated = await refreshTokens.RotateAsync(presented, cancellationToken);
        return rotated.Error is { } rotationError ? rotationError : accounts.IssueSession(user, tenant, rotated.Value!);
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = OpaqueToken.Hash(refreshToken);
        var familyId = await db.RefreshTokens
            .Where(t => t.TokenHash == hash && t.SubjectType == TokenSubjectType.User)
            .Select(t => (Guid?)t.FamilyId)
            .SingleOrDefaultAsync(cancellationToken);
        if (familyId is { } family)
        {
            await refreshTokens.RevokeFamilyAsync(family, cancellationToken);
        }
    }

    public async Task<MeResponse?> GetMeAsync(Guid userId, DateTimeOffset sessionExpiresAt, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null || user.Status != UserStatus.Active)
        {
            return null;
        }

        return accounts.ToMe(user, await accounts.FindTenantAsync(user.TenantId, cancellationToken), sessionExpiresAt);
    }

    public async Task<AuthResult<PanelSession>> ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        var user = await accounts.FindByIdAsync(userId, cancellationToken);
        if (user is null || !accounts.CanSignIn(user))
        {
            return AuthError.InvalidCredentials;
        }

        if (!accounts.VerifyPassword(user, request.CurrentPassword))
        {
            await accounts.RegisterFailureAsync(user, cancellationToken);
            return AuthError.InvalidCredentials;
        }

        if (PasswordPolicy.EqualsEmail(request.NewPassword, user.Email))
        {
            return AuthError.PasswordRejected(PasswordPolicy.SameAsEmailMessage);
        }

        if (string.Equals(request.CurrentPassword, request.NewPassword, StringComparison.Ordinal))
        {
            return AuthError.PasswordRejected(PasswordPolicy.SameAsCurrentMessage);
        }

        var tenant = await accounts.FindTenantAsync(user.TenantId, cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        user.SetPassword(passwordHasher.Hash(request.NewPassword), mustChangePassword: false);
        await refreshTokens.RevokeAllForSubjectAsync(TokenSubjectType.User, user.Id, cancellationToken);
        audit.ByUser(user, AuthAuditActions.UserPasswordChanged);
        var session = await accounts.StartSessionAsync(user, tenant, cancellationToken);
        if (session is null || !await accounts.TrySaveAsync(cancellationToken))
        {
            return AuthError.InvalidCredentials;
        }

        await transaction.CommitAsync(cancellationToken);
        return session;
    }

    public async Task<AuthResult<RecoveryCodesResponse>> RegenerateRecoveryCodesAsync(
        Guid userId,
        RegenerateRecoveryCodesRequest request,
        CancellationToken cancellationToken)
    {
        var user = await accounts.FindByIdAsync(userId, cancellationToken);
        if (user is null || !accounts.CanSignIn(user) || !user.IsTotpEnabled())
        {
            return AuthError.InvalidCredentials;
        }

        switch (accounts.VerifyTotp(user, request.Code, out _))
        {
            case TotpVerification.Unavailable:
                return AuthError.MfaUnavailable;
            case TotpVerification.Rejected:
                await accounts.RegisterFailureAsync(user, cancellationToken);
                return AuthError.InvalidCredentials;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (!await accounts.TryCompleteSignInAsync(user, cancellationToken))
        {
            return AuthError.InvalidCredentials;
        }

        var codes = await accounts.ReplaceRecoveryCodesAsync(user.Id, cancellationToken);
        audit.ByUser(user, AuthAuditActions.UserRecoveryCodesRegenerated);
        if (!await accounts.TrySaveAsync(cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            await accounts.RegisterFailureAsync(user, cancellationToken);
            return AuthError.InvalidCredentials;
        }

        await transaction.CommitAsync(cancellationToken);
        return new RecoveryCodesResponse(codes);
    }
}
