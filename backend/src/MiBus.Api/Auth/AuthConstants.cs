namespace MiBus.Api.Auth;

internal static class AuthClaimTypes
{
    public const string Subject = "sub";
    public const string TenantId = "tenant_id";
    public const string Role = "role";
    public const string JwtId = "jti";
    public const string Expiration = "exp";
    public const string Audience = "aud";
    public const string DriverId = "driver_id";
    public const string DeviceId = "device_id";
    public const string Purpose = "purpose";
    public const string StampFingerprint = "sst";
}

internal static class AuthAudiences
{
    public const string Panel = "mibus-panel";
    public const string Driver = "mibus-driver";
    public const string Challenge = "mibus-challenge";
}

internal static class AuthSchemes
{
    public const string Bearer = "Bearer";
}

internal static class AuthPolicies
{
    public const string Panel = "Panel";
    public const string Platform = "Platform";
    public const string TenantStaff = "TenantStaff";
    public const string TenantAdmin = "TenantAdmin";
    public const string Driver = DriverClaims.DriverPolicy;
}
