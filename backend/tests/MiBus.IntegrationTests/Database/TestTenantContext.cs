using MiBus.Application.Tenancy;

namespace MiBus.IntegrationTests.Database;

public sealed class TestTenantContext : ITenantContext
{
    public Guid? TenantId { get; set; }

    public bool IsResolved => TenantId.HasValue;
}
