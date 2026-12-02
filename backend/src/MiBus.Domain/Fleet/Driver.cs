using MiBus.Domain.Common;

namespace MiBus.Domain.Fleet;

public sealed class Driver : Entity, ITenantOwned
{
    public const int FullNameMaxLength = 120;
    public const int PinHashMaxLength = 512;
    public const int DeviceIdMaxLength = 128;
    public const int DeviceModelMaxLength = 120;

    private Driver()
    {
    }

    public Guid TenantId { get; private set; }

    public string FullName { get; private set; } = string.Empty;

    public string Ci { get; private set; } = string.Empty;

    public string Phone { get; private set; } = string.Empty;

    public string LicenseNumber { get; private set; } = string.Empty;

    public string LicenseCategory { get; private set; } = string.Empty;

    public DateOnly LicenseExpiresOn { get; private set; }

    public string PinHash { get; private set; } = string.Empty;

    public string? DeviceId { get; private set; }

    public string? DeviceModel { get; private set; }

    public DateTimeOffset? DeviceBoundAt { get; private set; }

    public DriverStatus Status { get; private set; }

    public int FailedLoginCount { get; private set; }

    public DateTimeOffset? LockoutUntil { get; private set; }

    public string SecurityStamp { get; private set; } = string.Empty;

    public DateTimeOffset? LastLoginAt { get; private set; }

    public static Driver Create(
        string fullName,
        string ci,
        string phone,
        string licenseNumber,
        string licenseCategory,
        DateOnly licenseExpiresOn,
        string pinHash)
    {
        var driver = new Driver
        {
            Status = DriverStatus.Active,
            PinHash = RequiredPinHash(pinHash),
            SecurityStamp = Common.SecurityStamp.New(),
        };
        driver.Update(fullName, ci, phone, licenseNumber, licenseCategory, licenseExpiresOn);
        return driver;
    }

    public void Update(
        string fullName,
        string ci,
        string phone,
        string licenseNumber,
        string licenseCategory,
        DateOnly licenseExpiresOn)
    {
        if (licenseExpiresOn == default)
        {
            throw new DomainException("Ingrese la fecha de vencimiento de la licencia.");
        }

        FullName = DomainText.RequiredName(fullName, FullNameMaxLength, "el nombre del chofer");
        Ci = FleetText.Ci(ci);
        Phone = FleetText.Phone(phone);
        LicenseNumber = FleetText.LicenseNumber(licenseNumber);
        LicenseCategory = FleetText.LicenseCategory(licenseCategory);
        LicenseExpiresOn = licenseExpiresOn;
    }

    public bool IsLicenseExpired(DateOnly today) => LicenseExpiresOn < today;

    public void ResetPin(string pinHash)
    {
        PinHash = RequiredPinHash(pinHash);
        FailedLoginCount = 0;
        LockoutUntil = null;
        RotateSecurityStamp();
    }

    public void BindDevice(string deviceId, string? deviceModel, DateTimeOffset boundAt)
    {
        var normalized = NormalizeDeviceId(deviceId);
        if (!string.Equals(DeviceId, normalized, StringComparison.Ordinal))
        {
            RotateSecurityStamp();
        }

        DeviceId = normalized;
        DeviceModel = DomainText.OptionalName(deviceModel, DeviceModelMaxLength, "el modelo del dispositivo");
        DeviceBoundAt = boundAt.ToUniversalTime();
    }

    public static string NormalizeDeviceId(string? deviceId)
    {
        var trimmed = deviceId?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            throw new DomainException("Ingrese el identificador del dispositivo.");
        }

        if (trimmed.Length > DeviceIdMaxLength)
        {
            throw new DomainException($"El identificador del dispositivo no puede tener más de {DeviceIdMaxLength} caracteres.");
        }

        return trimmed.Any(char.IsControl)
            ? throw new DomainException("El identificador del dispositivo tiene caracteres no válidos.")
            : trimmed;
    }

    public void UnbindDevice()
    {
        DeviceId = null;
        DeviceModel = null;
        DeviceBoundAt = null;
        RotateSecurityStamp();
    }

    public void Suspend()
    {
        if (Status == DriverStatus.Suspended)
        {
            throw new DomainException("El chofer ya está suspendido.");
        }

        Status = DriverStatus.Suspended;
        RotateSecurityStamp();
    }

    public void Reactivate()
    {
        if (Status == DriverStatus.Active)
        {
            throw new DomainException("El chofer ya está activo.");
        }

        Status = DriverStatus.Active;
        FailedLoginCount = 0;
        LockoutUntil = null;
    }

    public bool IsLockedOut(DateTimeOffset now) => LockoutUntil > now;

    public bool RegisterFailedLogin(DateTimeOffset now, int maxFailedAttempts, TimeSpan lockoutDuration)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxFailedAttempts);
        FailedLoginCount++;
        if (FailedLoginCount < maxFailedAttempts)
        {
            return false;
        }

        FailedLoginCount = 0;
        LockoutUntil = now.ToUniversalTime() + lockoutDuration;
        return true;
    }

    public void RegisterSuccessfulLogin(DateTimeOffset now)
    {
        FailedLoginCount = 0;
        LockoutUntil = null;
        LastLoginAt = now.ToUniversalTime();
    }

    public void RotateSecurityStamp() => SecurityStamp = Common.SecurityStamp.New();

    private static string RequiredPinHash(string? pinHash) =>
        string.IsNullOrWhiteSpace(pinHash) || pinHash.Length > PinHashMaxLength
            ? throw new ArgumentException("El hash del PIN no es válido.", nameof(pinHash))
            : pinHash;
}
