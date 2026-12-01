namespace MiBus.Domain.Common;

public interface ITenantScoped
{
    Guid? TenantId { get; }
}
