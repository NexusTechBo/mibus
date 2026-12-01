namespace MiBus.Application.Tenancy;

public interface ITenantContext
{
    Guid? TenantId { get; }

    bool IsResolved { get; }
}
