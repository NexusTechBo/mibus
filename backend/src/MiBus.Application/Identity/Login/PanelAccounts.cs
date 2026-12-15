using System.Security.Cryptography;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.Application.Platform;
using MiBus.Domain.Common;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MiBus.Application.Identity.Login;

public enum TotpVerification
{
    Accepted,

    Rejected,

    Unavailable,
}

public sealed partial class PanelAccounts(
    IPlatformDbContext db,
    IPasswordHasher passwordHasher,
    ITotpService totp,
    ITotpSecretProtector totpProtector,
    IAuthTokenIssuer tokenIssuer,
    RefreshTokenService refreshTokens,
    LoginAttempts attempts,
    LoginPolicyOptions policy,
    TimeProvider timeProvider,
    ILogger<PanelAccounts> logger)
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

    public Task RegisterFailureAsync(User user, CancellationToken cancellationToken) =>
        attempts.RegisterUserFailureAsync(user.Id, user.TenantId, cancellationToken);

    public TotpVerification VerifyTotp(User user, string code, out long acceptedStep)
    {
        acceptedStep = 0;
        if (user.TotpSecretEnc is null)
        {
            return TotpVerification.Rejected;
        }

        byte[] secret;
        try
        {
            secret = totpProtector.Unprotect(user.TotpSecretEnc, user.Id);
        }
        catch (CryptographicException error)
        {
            LogUnreadableTotpSecret(logger, error, user.Id);
            return TotpVerification.Unavailable;
        }

        if (totp.FindMatchingStep(secret, TotpCode.Normalize(code), Now) is not { } step || !user.TryUseTotpStep(step))
        {
            return TotpVerification.Rejected;
        }

        acceptedStep = step;
        return TotpVerification.Accepted;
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

    public Task<bool> TryCompleteSignInAsync(User user, CancellationToken cancellationToken) =>
        attempts.TryCompleteUserSignInAsync(user.Id, cancellationToken);

    public async Task<PanelSession?> StartSessionAsync(User user, Tenant? tenant, CancellationToken cancellationToken)
    {
        if (!await attempts.TryCompleteUserSignInAsync(user.Id, cancellationToken))
        {
            return null;
        }

        return IssueSession(user, tenant, refreshTokens.StartFamily(TokenSubjectType.User, user.Id, user.TenantId, null, user.SecurityStamp));
    }

    public PanelSession IssueSession(User user, Tenant? tenant, IssuedToken refreshToken)
    {
        var accessToken = tokenIssuer.IssuePanelAccessToken(user.Id, user.TenantId, user.Role);
        return new PanelSession(ToMe(user, tenant, accessToken.ExpiresAt), accessToken, refreshToken);
    }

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

    public MeResponse ToMe(User user, Tenant? tenant, DateTimeOffset sessionExpiresAt) => new(
        user.Id,
        user.Email,
        user.FullName,
        user.Role,
        tenant is null ? null : new MeTenant(tenant.Id, tenant.Name, tenant.Slug),
        sessionExpiresAt,
        SecondsUntil(sessionExpiresAt, Now));

    public static int SecondsUntil(DateTimeOffset expiresAt, DateTimeOffset now) =>
        expiresAt <= now ? 0 : (int)Math.Min(Math.Floor((expiresAt - now).TotalSeconds), int.MaxValue);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "No se pudo descifrar el secreto TOTP del usuario {UserId}: revise Auth:TotpEncryptionKey o reinicie su verificación en dos pasos.")]
    private static partial void LogUnreadableTotpSecret(ILogger logger, Exception error, Guid userId);
}
