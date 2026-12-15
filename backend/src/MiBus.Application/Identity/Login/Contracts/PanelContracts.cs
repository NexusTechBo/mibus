using MiBus.Domain.Identity;

namespace MiBus.Application.Identity.Login.Contracts;

public sealed record LoginRequest(string Email, string Password);

public enum LoginStatus
{
    Authenticated,

    MfaRequired,

    MfaSetupRequired,

    PasswordChangeRequired,
}

public sealed record LoginResponse(LoginStatus Status, string? ChallengeToken, MeResponse? Me);

public sealed record MfaLoginRequest(string ChallengeToken, string? Code = null, string? RecoveryCode = null);

public sealed record MfaSetupRequest(string ChallengeToken);

public sealed record MfaSetupResponse(string Secret, string OtpauthUri);

public sealed record MfaConfirmRequest(string ChallengeToken, string Code);

public sealed record MfaConfirmResponse(IReadOnlyList<string> RecoveryCodes, MeResponse Me);

public sealed record InitialPasswordRequest(string ChallengeToken, string NewPassword);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record RegenerateRecoveryCodesRequest(string Code);

public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

public sealed record MeResponse(
    Guid Id,
    string Email,
    string FullName,
    UserRole Role,
    MeTenant? Tenant,
    DateTimeOffset SessionExpiresAt,
    int SessionExpiresInSeconds);

public sealed record MeTenant(Guid Id, string Name, string Slug);

public sealed record RefreshResponse(DateTimeOffset SessionExpiresAt, int SessionExpiresInSeconds);
