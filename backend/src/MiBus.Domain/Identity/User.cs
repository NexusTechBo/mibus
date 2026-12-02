using MiBus.Domain.Common;

namespace MiBus.Domain.Identity;

public sealed class User : Entity, ITenantScoped
{
    public const int FullNameMaxLength = 120;
    public const int PasswordHashMaxLength = 512;
    public const int TotpSecretMaxLength = 512;

    private User()
    {
    }

    public Guid? TenantId { get; private set; }

    public string Email { get; private set; } = string.Empty;

    public string FullName { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public bool MustChangePassword { get; private set; }

    public string? TotpSecretEnc { get; private set; }

    public DateTimeOffset? TotpEnabledAt { get; private set; }

    public long? TotpLastStep { get; private set; }

    public UserRole Role { get; private set; }

    public UserStatus Status { get; private set; }

    public int FailedLoginCount { get; private set; }

    public DateTimeOffset? LockoutUntil { get; private set; }

    public string SecurityStamp { get; private set; } = string.Empty;

    public DateTimeOffset? LastLoginAt { get; private set; }

    public static User CreatePlatformAdmin(string email, string fullName, string passwordHash) =>
        Create(email, fullName, UserRole.PlatformAdmin, passwordHash);

    public static User CreateTenantUser(string email, string fullName, UserRole role, string passwordHash)
    {
        EnsureTenantRole(role);
        return Create(email, fullName, role, passwordHash);
    }

    public void Rename(string fullName) =>
        FullName = DomainText.RequiredName(fullName, FullNameMaxLength, "el nombre");

    public void ChangeRole(UserRole role)
    {
        if (Role == UserRole.PlatformAdmin)
        {
            throw new DomainException("No se puede cambiar el rol de un administrador de la plataforma.");
        }

        EnsureTenantRole(role);
        if (Role != role)
        {
            Role = role;
            RotateSecurityStamp();
        }
    }

    public void SetPassword(string passwordHash, bool mustChangePassword)
    {
        PasswordHash = RequiredHash(passwordHash);
        MustChangePassword = mustChangePassword;
        RotateSecurityStamp();
    }

    public void Disable()
    {
        if (Status == UserStatus.Disabled)
        {
            throw new DomainException("El usuario ya está deshabilitado.");
        }

        Status = UserStatus.Disabled;
        RotateSecurityStamp();
    }

    public void Enable()
    {
        if (Status == UserStatus.Active)
        {
            throw new DomainException("El usuario ya está habilitado.");
        }

        Status = UserStatus.Active;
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

    public bool IsTotpEnabled() => TotpEnabledAt is not null;

    public void StartTotpEnrollment(string totpSecretEnc)
    {
        if (IsTotpEnabled())
        {
            throw new DomainException("La verificación en dos pasos ya está activada.");
        }

        TotpSecretEnc = string.IsNullOrWhiteSpace(totpSecretEnc) || totpSecretEnc.Length > TotpSecretMaxLength
            ? throw new ArgumentException("El secreto TOTP cifrado no es válido.", nameof(totpSecretEnc))
            : totpSecretEnc;
        TotpLastStep = null;
    }

    public void CompleteTotpEnrollment(long acceptedStep, DateTimeOffset now)
    {
        if (IsTotpEnabled() || TotpSecretEnc is null)
        {
            throw new DomainException("No hay una activación de la verificación en dos pasos pendiente.");
        }

        TotpEnabledAt = now.ToUniversalTime();
        TotpLastStep = acceptedStep;
    }

    public bool TryUseTotpStep(long step)
    {
        if (TotpLastStep >= step)
        {
            return false;
        }

        TotpLastStep = step;
        return true;
    }

    public void RotateSecurityStamp() => SecurityStamp = Common.SecurityStamp.New();

    private static User Create(string email, string fullName, UserRole role, string passwordHash) => new()
    {
        Email = EmailAddress.Normalize(email),
        FullName = DomainText.RequiredName(fullName, FullNameMaxLength, "el nombre"),
        PasswordHash = RequiredHash(passwordHash),
        MustChangePassword = true,
        Role = role,
        Status = UserStatus.Active,
        SecurityStamp = Common.SecurityStamp.New(),
    };

    private static void EnsureTenantRole(UserRole role)
    {
        if (role is not (UserRole.TenantAdmin or UserRole.TenantOperator))
        {
            throw new DomainException("El rol no corresponde a un usuario de la central.");
        }
    }

    private static string RequiredHash(string? hash) =>
        string.IsNullOrWhiteSpace(hash) || hash.Length > PasswordHashMaxLength
            ? throw new ArgumentException("El hash de la contraseña no es válido.", nameof(hash))
            : hash;
}
