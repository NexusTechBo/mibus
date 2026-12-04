using System.Globalization;
using MiBus.Application.Tenancy;

namespace MiBus.Api.Tenancy;

internal sealed class HttpTenantContext(IHttpContextAccessor httpContextAccessor) : ITenantContext, ITenantContextOverride
{
    public const string TenantIdClaim = "tenant_id";

    private Guid? _override;

    public Guid? TenantId => _override ?? ClaimedTenantId;

    public bool IsResolved => TenantId.HasValue;

    private Guid? ClaimedTenantId
    {
        get
        {
            var user = httpContextAccessor.HttpContext?.User;
            if (user?.Identity?.IsAuthenticated != true)
            {
                return null;
            }

            var values = user.FindAll(TenantIdClaim).Select(claim => claim.Value).ToList();
            return values.Count == 1
                && Guid.TryParse(values[0], CultureInfo.InvariantCulture, out var tenantId)
                && tenantId != Guid.Empty
                    ? tenantId
                    : null;
        }
    }

    public IDisposable Override(Guid tenantId)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("El tenant de la anulación no puede estar vacío.", nameof(tenantId));
        }

        if (_override is not null)
        {
            throw new InvalidOperationException("Ya hay una anulación de tenant activa en este alcance; no se pueden anidar.");
        }

        if (ClaimedTenantId is { } claimed && claimed != tenantId)
        {
            throw new InvalidOperationException("La anulación de tenant no coincide con el tenant del usuario autenticado.");
        }

        _override = tenantId;
        return new Scope(this, tenantId);
    }

    private sealed class Scope(HttpTenantContext owner, Guid tenantId) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (owner._override == tenantId)
            {
                owner._override = null;
            }
        }
    }
}
