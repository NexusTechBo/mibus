using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Identity;
using MiBus.Application.Persistence;
using MiBus.Application.Shifts;
using MiBus.Application.Tracking.Live;
using MiBus.Domain.Fleet;
using MiBus.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Fleet;

public sealed class DriverService(
    IAppDbContext db,
    IPasswordHasher passwordHasher,
    ICurrentUser currentUser,
    IRowLocks rowLocks,
    ShiftClosures shiftClosures,
    IShiftLiveEvents liveEvents,
    TimeProvider timeProvider)
{
    public const int MaxLicenseWindowDays = 3650;

    public Task<PagedResult<DriverResponse>> ListAsync(
        DriverStatus? status,
        string? q,
        int? licenseExpiresWithinDays,
        PageRequest page,
        CancellationToken cancellationToken)
    {
        var term = RequestErrors.SearchTerm(q);
        var drivers = db.Drivers.AsNoTracking();
        if (status is { } driverStatus)
        {
            drivers = drivers.Where(d => d.Status == driverStatus);
        }

        if (term is not null)
        {
            var code = RequestErrors.CompactCode(term);
            drivers = drivers.Where(d => d.FullName.ToLower().Contains(term) || d.Ci.ToLower().Contains(code));
        }

        if (licenseExpiresWithinDays is { } days)
        {
            if (days is < 0 or > MaxLicenseWindowDays)
            {
                throw RequestErrors.Invalid(
                    "licenseExpiresWithinDays",
                    $"Los días hasta el vencimiento deben estar entre 0 y {MaxLicenseWindowDays}.");
            }

            var limit = BoliviaTime.Today(timeProvider).AddDays(days);
            drivers = drivers.Where(d => d.LicenseExpiresOn <= limit);
        }

        var ordered = licenseExpiresWithinDays is null
            ? drivers.OrderBy(d => d.FullName).ThenBy(d => d.Id)
            : drivers.OrderBy(d => d.LicenseExpiresOn).ThenBy(d => d.FullName).ThenBy(d => d.Id);

        return ordered
            .Select(d => new DriverResponse(
                d.Id,
                d.FullName,
                d.Ci,
                d.Phone,
                d.LicenseNumber,
                d.LicenseCategory,
                d.LicenseExpiresOn,
                d.Status,
                d.DeviceId != null,
                d.LastLoginAt,
                d.CreatedAt,
                d.UpdatedAt,
                EF.Property<uint>(d, ConcurrencyToken.Property)))
            .ToPagedResultAsync(page, cancellationToken);
    }

    public async Task<DriverDetailResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await db.Drivers.AsNoTracking()
            .Where(d => d.Id == id)
            .Select(d => new { Driver = d, Version = EF.Property<uint>(d, ConcurrencyToken.Property) })
            .SingleOrDefaultAsync(cancellationToken);
        return found is null ? null : ToDetail(found.Driver, found.Version);
    }

    public async Task<CreateDriverResponse> CreateAsync(CreateDriverRequest request, CancellationToken cancellationToken)
    {
        var pin = DriverPin.Generate();
        var driver = Driver.Create(
            request.FullName,
            request.Ci,
            request.Phone,
            request.LicenseNumber,
            request.LicenseCategory,
            request.LicenseExpiresOn,
            passwordHasher.Hash(pin));
        db.Drivers.Add(driver);
        Audit(AuditActions.DriverCreated, driver, Snapshot(driver));
        await db.SaveChangesAsync(cancellationToken);
        return new CreateDriverResponse(ToDetail(driver, db.VersionOf(driver)), pin);
    }

    public async Task<DriverDetailResponse?> UpdateAsync(Guid id, UpdateDriverRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await rowLocks.LockDriverAsync(id, cancellationToken);
        var driver = await db.Drivers.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (driver is null)
        {
            return null;
        }

        db.ExpectVersion(driver, request.Version);
        var before = Details.Of(driver);
        driver.Update(
            request.FullName,
            request.Ci,
            request.Phone,
            request.LicenseNumber,
            request.LicenseCategory,
            request.LicenseExpiresOn);
        if (Details.Of(driver) != before)
        {
            Audit(AuditActions.DriverUpdated, driver, Snapshot(driver));
        }

        Shift? closedShift = null;
        if (request.Status != driver.Status)
        {
            if (request.Status == DriverStatus.Suspended)
            {
                driver.Suspend();
                Audit(AuditActions.DriverSuspended, driver);
                closedShift = await shiftClosures.ForceCloseForDriverAsync(driver.Id, ShiftClosures.DriverSuspendedNote, cancellationToken);
            }
            else
            {
                driver.Reactivate();
                Audit(AuditActions.DriverReactivated, driver);
            }
        }

        await db.SaveVersionedChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (closedShift is not null)
        {
            await liveEvents.ShiftClosedAsync(closedShift);
        }

        return ToDetail(driver, db.VersionOf(driver));
    }

    public async Task<DriverPinResponse?> ResetPinAsync(Guid id, CancellationToken cancellationToken)
    {
        var driver = await db.Drivers.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (driver is null)
        {
            return null;
        }

        var pin = DriverPin.Generate();
        driver.ResetPin(passwordHasher.Hash(pin));
        Audit(AuditActions.DriverPinReset, driver);
        await db.SaveChangesAsync(cancellationToken);
        return new DriverPinResponse(pin);
    }

    public async Task<bool> UnlinkDeviceAsync(Guid id, CancellationToken cancellationToken)
    {
        var driver = await db.Drivers.SingleOrDefaultAsync(d => d.Id == id, cancellationToken);
        if (driver is null)
        {
            return false;
        }

        var previousModel = driver.DeviceModel;
        var hadDevice = driver.DeviceId is not null;
        driver.UnbindDevice();
        Audit(AuditActions.DriverDeviceUnlinked, driver, new { hadDevice, deviceModel = previousModel });
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private void Audit(string action, Driver driver, object? data = null) =>
        db.AuditLogs.Add(AuditTrail.ByUser(currentUser.UserId, action, AuditEntities.Driver, driver.Id, data));

    private static object Snapshot(Driver driver) => new
    {
        fullName = driver.FullName,
        licenseNumber = driver.LicenseNumber,
        licenseCategory = driver.LicenseCategory,
        licenseExpiresOn = driver.LicenseExpiresOn,
    };

    private sealed record Details(
        string FullName,
        string Ci,
        string Phone,
        string LicenseNumber,
        string LicenseCategory,
        DateOnly LicenseExpiresOn)
    {
        public static Details Of(Driver driver) => new(
            driver.FullName,
            driver.Ci,
            driver.Phone,
            driver.LicenseNumber,
            driver.LicenseCategory,
            driver.LicenseExpiresOn);
    }

    private static DriverDetailResponse ToDetail(Driver driver, uint version) => new(
        driver.Id,
        driver.FullName,
        driver.Ci,
        driver.Phone,
        driver.LicenseNumber,
        driver.LicenseCategory,
        driver.LicenseExpiresOn,
        driver.Status,
        driver.DeviceId is not null && driver.DeviceBoundAt is { } boundAt ? new DriverDevice(driver.DeviceModel, boundAt) : null,
        driver.LastLoginAt,
        driver.CreatedAt,
        driver.UpdatedAt,
        version);
}
