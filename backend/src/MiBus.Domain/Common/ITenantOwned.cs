namespace MiBus.Domain.Common;

public interface ITenantOwned
{
    Guid TenantId { get; }
}
