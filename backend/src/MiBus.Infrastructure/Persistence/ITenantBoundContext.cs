namespace MiBus.Infrastructure.Persistence;

internal interface ITenantBoundContext
{
    Guid? CurrentTenantId { get; }
}
