using MiBus.Application.Identity.Login.Contracts;
using MiBus.Application.Platform;
using MiBus.Domain.Tenancy;

namespace MiBus.Application.Identity.Login;

public sealed class PanelLoginService(
    IPlatformDbContext db,
    PanelAccounts accounts,
    IPasswordHasher passwordHasher,
    AuthAudit audit)
{
    public async Task<AuthResult<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await accounts.FindByEmailAsync(request.Email, cancellationToken);
        if (user is null || !accounts.CanSignIn(user))
        {
            accounts.VerifyPassword(null, request.Password);
            return AuthError.InvalidCredentials;
        }

        if (!accounts.VerifyPassword(user, request.Password))
        {
            await accounts.RegisterFailureAsync(user, cancellationToken);
            return AuthError.InvalidCredentials;
        }

        var tenant = await accounts.FindTenantAsync(user.TenantId, cancellationToken);
        if (tenant?.Status == TenantStatus.Suspended)
        {
            return AuthError.TenantSuspended;
        }

        return accounts.NextStep(user);
    }

    public async Task<AuthResult<PanelLoginResult>> VerifyMfaAsync(MfaLoginRequest request, CancellationToken cancellationToken)
    {
        var (user, tenant, error) = await accounts.ResolveChallengeAsync(request.ChallengeToken, ChallengePurpose.Mfa, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var verification = string.IsNullOrWhiteSpace(request.RecoveryCode)
            ? accounts.VerifyTotp(user!, request.Code ?? string.Empty, out _)
            : await accounts.TryUseRecoveryCodeAsync(user!, request.RecoveryCode, cancellationToken)
                ? TotpVerification.Accepted
                : TotpVerification.Rejected;

        if (verification == TotpVerification.Unavailable)
        {
            return AuthError.MfaUnavailable;
        }

        if (verification == TotpVerification.Accepted && !string.IsNullOrWhiteSpace(request.RecoveryCode))
        {
            audit.ByUser(user!, AuthAuditActions.UserRecoveryCodeUsed);
        }

        var session = verification == TotpVerification.Accepted
            ? await accounts.StartSessionAsync(user!, tenant, cancellationToken)
            : null;
        if (session is null || !await accounts.TrySaveAsync(cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            await accounts.RegisterFailureAsync(user!, cancellationToken);
            return AuthError.InvalidCredentials;
        }

        await transaction.CommitAsync(cancellationToken);
        return new PanelLoginResult(new LoginResponse(LoginStatus.Authenticated, null, session.Me), session);
    }

    public async Task<AuthResult<MfaSetupResponse>> SetupMfaAsync(MfaSetupRequest request, CancellationToken cancellationToken)
    {
        var (user, _, error) = await accounts.ResolveChallengeAsync(request.ChallengeToken, ChallengePurpose.MfaSetup, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (user!.IsTotpEnabled())
        {
            return AuthError.InvalidChallenge;
        }

        var setup = accounts.StartTotpEnrollment(user);
        return await accounts.TrySaveAsync(cancellationToken) ? setup : AuthError.InvalidChallenge;
    }

    public async Task<AuthResult<MfaConfirmResult>> ConfirmMfaAsync(MfaConfirmRequest request, CancellationToken cancellationToken)
    {
        var (user, tenant, error) = await accounts.ResolveChallengeAsync(request.ChallengeToken, ChallengePurpose.MfaSetup, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (user!.IsTotpEnabled() || user.TotpSecretEnc is null)
        {
            return AuthError.InvalidChallenge;
        }

        switch (accounts.VerifyTotp(user, request.Code, out var step))
        {
            case TotpVerification.Unavailable:
                return AuthError.MfaUnavailable;
            case TotpVerification.Rejected:
                await accounts.RegisterFailureAsync(user, cancellationToken);
                return AuthError.InvalidCredentials;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        user.CompleteTotpEnrollment(step, accounts.Now);
        var recoveryCodes = await accounts.ReplaceRecoveryCodesAsync(user.Id, cancellationToken);
        audit.ByUser(user, AuthAuditActions.UserMfaEnrolled);
        var session = await accounts.StartSessionAsync(user, tenant, cancellationToken);
        if (session is null || !await accounts.TrySaveAsync(cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            await accounts.RegisterFailureAsync(user, cancellationToken);
            return AuthError.InvalidCredentials;
        }

        await transaction.CommitAsync(cancellationToken);
        return new MfaConfirmResult(new MfaConfirmResponse(recoveryCodes, session.Me), session);
    }

    public async Task<AuthResult<LoginResponse>> SetInitialPasswordAsync(InitialPasswordRequest request, CancellationToken cancellationToken)
    {
        var (user, _, error) = await accounts.ResolveChallengeAsync(request.ChallengeToken, ChallengePurpose.PasswordInitial, cancellationToken);
        if (error is not null)
        {
            return error;
        }

        if (!user!.MustChangePassword)
        {
            return AuthError.InvalidChallenge;
        }

        if (PasswordPolicy.EqualsEmail(request.NewPassword, user.Email))
        {
            return AuthError.PasswordRejected(PasswordPolicy.SameAsEmailMessage);
        }

        if (accounts.VerifyPassword(user, request.NewPassword))
        {
            return AuthError.PasswordRejected(PasswordPolicy.SameAsCurrentMessage);
        }

        user.SetPassword(passwordHasher.Hash(request.NewPassword), mustChangePassword: false);
        audit.ByUser(user, AuthAuditActions.UserPasswordInitialSet);
        return await accounts.TrySaveAsync(cancellationToken) ? accounts.NextStep(user) : AuthError.InvalidChallenge;
    }
}
