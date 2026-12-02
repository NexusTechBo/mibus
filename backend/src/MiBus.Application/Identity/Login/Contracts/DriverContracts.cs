namespace MiBus.Application.Identity.Login.Contracts;

public sealed record DriverLoginRequest(
    string Ci,
    string Pin,
    string DeviceId,
    string? DeviceModel = null,
    string? TenantSlug = null);

public sealed record DriverRefreshRequest(string RefreshToken, string DeviceId);

public sealed record DriverLogoutRequest(string RefreshToken);

public sealed record DriverSessionResponse(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt,
    DriverProfile Driver);

public sealed record DriverProfile(Guid Id, string FullName, DriverTenant Tenant);

public sealed record DriverTenant(Guid Id, string Name);

public sealed record DriverTenantOption(string Slug, string Name);
