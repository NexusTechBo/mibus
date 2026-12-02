using MiBus.Application.Identity.Login.Contracts;

namespace MiBus.Application.Identity.Login;

public enum AuthErrorCode
{
    InvalidCredentials,

    InvalidChallenge,

    InvalidRefreshToken,

    TenantSuspended,

    DriverSuspended,

    DeviceNotLinked,

    TenantSelectionRequired,

    PasswordRejected,

    RefreshConflict,

    MfaUnavailable,
}

public sealed record AuthError(AuthErrorCode Code, string? Detail = null, IReadOnlyList<DriverTenantOption>? Tenants = null)
{
    public static readonly AuthError InvalidCredentials = new(AuthErrorCode.InvalidCredentials);

    public static readonly AuthError InvalidChallenge = new(AuthErrorCode.InvalidChallenge);

    public static readonly AuthError InvalidRefreshToken = new(AuthErrorCode.InvalidRefreshToken);

    public static readonly AuthError TenantSuspended = new(AuthErrorCode.TenantSuspended);

    public static readonly AuthError DriverSuspended = new(AuthErrorCode.DriverSuspended);

    public static readonly AuthError DeviceNotLinked = new(AuthErrorCode.DeviceNotLinked);

    public static readonly AuthError RefreshConflict = new(AuthErrorCode.RefreshConflict);

    public static readonly AuthError MfaUnavailable = new(AuthErrorCode.MfaUnavailable);

    public static AuthError PasswordRejected(string detail) => new(AuthErrorCode.PasswordRejected, detail);

    public static AuthError TenantSelectionRequired(IReadOnlyList<DriverTenantOption> tenants) =>
        new(AuthErrorCode.TenantSelectionRequired, Tenants: tenants);
}

public readonly record struct AuthResult<T>(T? Value, AuthError? Error)
    where T : class
{
    public static implicit operator AuthResult<T>(T value) => new(value, null);

    public static implicit operator AuthResult<T>(AuthError error) => new(null, error);
}

public sealed record PanelSession(MeResponse Me, IssuedToken AccessToken, IssuedToken RefreshToken);

public sealed record PanelLoginResult(LoginResponse Response, PanelSession? Session);

public sealed record MfaConfirmResult(MfaConfirmResponse Response, PanelSession Session);
