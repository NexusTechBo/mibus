using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Claims;
using MiBus.Application.Tracking;
using MiBus.Domain;

namespace MiBus.Api.Auth;

/// <summary>Nombres de claims, roles y políticas del chofer. Los mismos que usará el JWT del Hito 2.</summary>
internal static class DriverClaims
{
    public const string TenantId = "tenant_id";
    public const string BusId = "bus_id";
    public const string LineId = "line_id";
    public const string Direction = "direction";

    /// <summary>Rol del chofer.</summary>
    public const string DriverRole = "Driver";

    /// <summary>Política que exige un usuario autenticado con rol <see cref="DriverRole"/>.</summary>
    public const string DriverPolicy = "Driver";

    /// <summary>Arma la identidad del emisor de posiciones desde los claims (nunca desde el payload).</summary>
    public static bool TryGetPositionSender(
        this ClaimsPrincipal? user,
        [NotNullWhen(true)] out PositionSender? sender)
    {
        sender = null;
        if (user is null
            || !TryGetGuid(user, TenantId, out var tenantId)
            || !TryGetGuid(user, BusId, out var busId)
            || !TryGetGuid(user, LineId, out var lineId)
            || !Enum.TryParse<Domain.Direction>(user.FindFirstValue(Direction), ignoreCase: false, out var direction)
            || !Enum.IsDefined(direction))
        {
            return false;
        }

        sender = new PositionSender(tenantId, busId, lineId, direction);
        return true;
    }

    private static bool TryGetGuid(ClaimsPrincipal user, string claimType, out Guid value) =>
        Guid.TryParse(user.FindFirstValue(claimType), CultureInfo.InvariantCulture, out value) && value != Guid.Empty;
}
