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
    public string Ci { get; init; } = string.Empty;

    public bool UsesLinkedPhone => !DeviceBoundNow && DeviceId != DevelopmentDriverAccess.DeviceId;
}

public sealed class DevelopmentDriverAccess(IPlatformDbContext db, AuthAudit audit, TimeProvider timeProvider)
{
    public const string DeviceId = "mibus-dev-device";
    public const string DeviceModel = "Dispositivo de desarrollo";
    public const string Source = "dev-driver-token";

    public async Task<DevelopmentDriver> PrepareAsync(string ci, string tenantSlug, CancellationToken cancellationToken)
    {
        var tenant = await ActiveTenantAsync(tenantSlug, cancellationToken);
        var slug = tenant.Slug;
        var normalizedCi = FleetText.Ci(ci);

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

    public async Task<IReadOnlyList<DevelopmentDriver>> PrepareAllAsync(string tenantSlug, CancellationToken cancellationToken)
    {
        var tenant = await ActiveTenantAsync(tenantSlug, cancellationToken);
        var drivers = await db.Drivers
            .Where(d => d.TenantId == tenant.Id && d.Status == DriverStatus.Active)
            .OrderBy(d => d.Ci)
            .ToListAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var bound = new HashSet<Guid>();
        foreach (var driver in drivers.Where(d => d.DeviceId is null))
        {
            driver.BindDevice(DeviceId, DeviceModel, now);
            audit.BySystem(
                AuthAuditActions.DriverDeviceBound,
                AuthAudit.DriverEntity,
                driver.Id,
                driver.TenantId,
                new { deviceId = DeviceId, deviceModel = DeviceModel, source = Source });
            bound.Add(driver.Id);
        }

        if (bound.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return [.. drivers.Select(driver =>
            new DevelopmentDriver(driver.Id, tenant.Id, tenant.Slug, driver.FullName, driver.DeviceId!, bound.Contains(driver.Id)) { Ci = driver.Ci })];
    }

    private async Task<Tenant> ActiveTenantAsync(string tenantSlug, CancellationToken cancellationToken)
    {
        var slug = Tenant.NormalizeSlug(tenantSlug);
        var tenant = await db.Tenants.AsNoTracking().SingleOrDefaultAsync(t => t.Slug == slug, cancellationToken)
            ?? throw new DomainException($"No existe la central '{slug}'.");
        return tenant.Status == TenantStatus.Active
            ? tenant
            : throw new DomainException($"La central '{slug}' está suspendida.");
    }
}
