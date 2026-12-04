using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Claims;
using MiBus.Application.Tracking;

namespace MiBus.Api.Auth;

internal static class DriverClaims
{
    public const string DriverRole = "Driver";

    public const string DriverPolicy = "Driver";

    public static bool TryGetDriverIdentity(this ClaimsPrincipal? user, [NotNullWhen(true)] out DriverIdentity? driver)
    {
        driver = null;
        if (user?.Identity?.IsAuthenticated != true
            || !TryGetSingleGuid(user, AuthClaimTypes.TenantId, out var tenantId)
            || !TryGetSingleGuid(user, AuthClaimTypes.DriverId, out var driverId))
        {
            return false;
        }

        driver = new DriverIdentity(tenantId, driverId);
        return true;
    }

    internal static bool TryGetSingleGuid(ClaimsPrincipal user, string claimType, out Guid value)
    {
        value = Guid.Empty;
        var claims = user.FindAll(claimType).ToList();
        return claims.Count == 1
            && Guid.TryParse(claims[0].Value, CultureInfo.InvariantCulture, out value)
            && value != Guid.Empty;
    }
}
