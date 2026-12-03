namespace MiBus.Application.Tenancy;

public interface ITenantContextOverride
{
    IDisposable Override(Guid tenantId);
}
