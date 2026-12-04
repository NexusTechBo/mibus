using MiBus.Application.Platform;
using MiBus.Domain.Common;
using MiBus.Domain.Fleet;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Identity.Login;

public sealed record DevelopmentDriver(
    Guid DriverId,
    Guid TenantId,
    string TenantSlug,
    string FullName,
    string DeviceId,
    bool DeviceBoundNow)
{
    public bool UsesLinkedPhone => !DeviceBoundNow && DeviceId != DevelopmentDriverAccess.DeviceId;
}

public sealed class DevelopmentDriverAccess(IPlatformDbContext db, AuthAudit audit, TimeProvider timeProvider)
{
    public const string DeviceId = "mibus-dev-device";
    public const string DeviceModel = "Dispositivo de desarrollo";
    public const string Source = "dev-driver-token";

    public async Task<DevelopmentDriver> PrepareAsync(string ci, string tenantSlug, CancellationToken cancellationToken)
    {
        var slug = Tenant.NormalizeSlug(tenantSlug);
        var normalizedCi = FleetText.Ci(ci);
        var tenant = await db.Tenants.AsNoTracking().SingleOrDefaultAsync(t => t.Slug == slug, cancellationToken)
            ?? throw new DomainException($"No existe la central '{slug}'.");
        if (tenant.Status != TenantStatus.Active)
        {
            throw new DomainException($"La central '{slug}' está suspendida.");
        }

        var driver = await db.Drivers.SingleOrDefaultAsync(d => d.TenantId == tenant.Id && d.Ci == normalizedCi, cancellationToken)
            ?? throw new DomainException($"No existe un chofer con CI {normalizedCi} en la central '{slug}'.");
        if (driver.Status != DriverStatus.Active)
        {
            throw new DomainException($"El chofer {driver.FullName} está suspendido.");
        }

        var boundNow = false;
        if (driver.DeviceId is null)
        {
            driver.BindDevice(DeviceId, DeviceModel, timeProvider.GetUtcNow());
            audit.BySystem(
                AuthAuditActions.DriverDeviceBound,
                AuthAudit.DriverEntity,
                driver.Id,
                driver.TenantId,
                new { deviceId = DeviceId, deviceModel = DeviceModel, source = Source });
            await db.SaveChangesAsync(cancellationToken);
            boundNow = true;
        }

        return new DevelopmentDriver(driver.Id, tenant.Id, tenant.Slug, driver.FullName, driver.DeviceId!, boundNow);
    }
}
