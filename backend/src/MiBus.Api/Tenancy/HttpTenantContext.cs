using System.Globalization;
using MiBus.Application.Tenancy;

namespace MiBus.Api.Tenancy;

internal sealed class HttpTenantContext(IHttpContextAccessor httpContextAccessor) : ITenantContext
{
    public const string TenantIdClaim = "tenant_id";

    public Guid? TenantId
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
            {
                return null;
            }

            var values = user.FindAll(TenantIdClaim).Select(claim => claim.Value).Distinct(StringComparer.Ordinal).ToList();
            return values.Count == 1
                && Guid.TryParse(values[0], CultureInfo.InvariantCulture, out var tenantId)
                && tenantId != Guid.Empty
                    ? tenantId
                    : null;
        }
    }

    public bool IsResolved => TenantId.HasValue;
}
