using MiBus.Application.Identity.Login.Contracts;
using MiBus.Application.Platform;
using MiBus.Domain.Common;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Identity.Login;

public sealed class PanelAccounts(
    IPlatformDbContext db,
    IPasswordHasher passwordHasher,
    ITotpService totp,
    ITotpSecretProtector totpProtector,
    IAuthTokenIssuer tokenIssuer,
    RefreshTokenService refreshTokens,
    AuthAudit audit,
    LoginPolicyOptions policy,
    TimeProvider timeProvider)
{
    public DateTimeOffset Now => timeProvider.GetUtcNow();

    public async Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        string normalized;
        try
        {
            normalized = EmailAddress.Normalize(email);
        }
        catch (DomainException)
        {
            return null;
        }

        return await db.Users.SingleOrDefaultAsync(u => u.Email == normalized, cancellationToken);
    }

    public Task<User?> FindByIdAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);

    public async Task<Tenant?> FindTenantAsync(Guid? tenantId, CancellationToken cancellationToken) =>
        tenantId is { } id
            ? await db.Tenants.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, cancellationToken)
            : null;

    public bool CanSignIn(User user) => user.Status == UserStatus.Active && !user.IsLockedOut(Now);

    public bool VerifyPassword(User? user, string password) => passwordHasher.Verify(user?.PasswordHash, password);

    public async Task RegisterFailureAsync(User user, CancellationToken cancellationToken)
    {
        if (user.RegisterFailedLogin(Now, policy.MaxFailedAttempts, policy.LockoutDuration))
        {
            audit.BySystem(
                AuthAuditActions.UserLockedOut,
                AuthAudit.UserEntity,
                user.Id,
                user.TenantId,
                new { lockoutUntil = user.LockoutUntil });
        }

        await TrySaveAsync(cancellationToken);
    }

    public bool TryAcceptTotp(User user, string code, out long acceptedStep)
    {
        acceptedStep = 0;
        if (user.TotpSecretEnc is null)
        {
            return false;
        }

        var secret = totpProtector.Unprotect(user.TotpSecretEnc, user.Id);
        if (totp.FindMatchingStep(secret, TotpCode.Normalize(code), Now) is not { } step || !user.TryUseTotpStep(step))
        {
            return false;
        }

        acceptedStep = step;
        return true;
    }

    public MfaSetupResponse StartTotpEnrollment(User user)
    {
        var secret = totp.GenerateSecret();
        user.StartTotpEnrollment(totpProtector.Protect(secret, user.Id));
        return new MfaSetupResponse(totp.ToBase32(secret), totp.BuildOtpAuthUri(secret, user.Email));
    }

    public async Task<bool> TryUseRecoveryCodeAsync(User user, string recoveryCode, CancellationToken cancellationToken)
    {
        var hash = RecoveryCodes.Hash(recoveryCode);
        DateTimeOffset? usedAt = Now;
        var used = await db.UserRecoveryCodes
            .Where(c => c.UserId == user.Id && c.UsedAt == null && c.CodeHash == hash)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAt, usedAt), cancellationToken);
        return used > 0;
    }

    public async Task<string[]> ReplaceRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken)
    {
        await db.UserRecoveryCodes.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        var codes = RecoveryCodes.Generate(policy.RecoveryCodeCount);
        db.UserRecoveryCodes.AddRange(codes.Select(code => UserRecoveryCode.Create(userId, RecoveryCodes.Hash(code))));
        return codes;
    }

    public PanelSession StartSession(User user, Tenant? tenant)
    {
        user.RegisterSuccessfulLogin(Now);
        return IssueSession(user, tenant, refreshTokens.StartFamily(TokenSubjectType.User, user.Id, user.TenantId, null, user.SecurityStamp));
    }

    public PanelSession IssueSession(User user, Tenant? tenant, IssuedToken refreshToken) =>
        new(ToMe(user, tenant), tokenIssuer.IssuePanelAccessToken(user.Id, user.TenantId, user.Role), refreshToken);

    public LoginResponse NextStep(User user)
    {
        var (status, purpose) = user switch
        {
            { MustChangePassword: true } => (LoginStatus.PasswordChangeRequired, ChallengePurpose.PasswordInitial),
            _ when !user.IsTotpEnabled() => (LoginStatus.MfaSetupRequired, ChallengePurpose.MfaSetup),
            _ => (LoginStatus.MfaRequired, ChallengePurpose.Mfa),
        };

        var challenge = tokenIssuer.IssueChallenge(user.Id, purpose, SecurityStampFingerprint.Of(user.SecurityStamp));
        return new LoginResponse(status, challenge.Value, null);
    }

    public async Task<(User? User, Tenant? Tenant, AuthError? Error)> ResolveChallengeAsync(
        string challengeToken,
        ChallengePurpose purpose,
        CancellationToken cancellationToken)
    {
        var ticket = await tokenIssuer.ReadChallengeAsync(challengeToken, cancellationToken);
        if (ticket is null || ticket.Purpose != purpose)
        {
            return (null, null, AuthError.InvalidChallenge);
        }

        var user = await FindByIdAsync(ticket.UserId, cancellationToken);
        if (user is null || !SecurityStampFingerprint.Matches(user.SecurityStamp, ticket.StampFingerprint))
        {
            return (null, null, AuthError.InvalidChallenge);
        }

        if (!CanSignIn(user))
        {
            return (null, null, AuthError.InvalidCredentials);
        }

        var tenant = await FindTenantAsync(user.TenantId, cancellationToken);
        return tenant?.Status == TenantStatus.Suspended
            ? (null, null, AuthError.TenantSuspended)
            : (user, tenant, null);
    }

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    public static MeResponse ToMe(User user, Tenant? tenant) => new(
        user.Id,
        user.Email,
        user.FullName,
        user.Role,
        tenant is null ? null : new MeTenant(tenant.Id, tenant.Name, tenant.Slug));
}
