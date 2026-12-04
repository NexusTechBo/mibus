using MiBus.Application.Tenancy;

namespace MiBus.Worker.Tenancy;

public sealed class WorkerTenantContext : ITenantContext, ITenantContextOverride
{
    private Guid? _override;

    public Guid? TenantId => _override;

    public bool IsResolved => _override.HasValue;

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

        _override = tenantId;
        return new Scope(this, tenantId);
    }

    private sealed class Scope(WorkerTenantContext owner, Guid tenantId) : IDisposable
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
