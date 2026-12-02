using MiBus.Application.Identity;
using MiBus.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Platform.Bootstrap;

public enum PlatformAdminBootstrapStatus
{
    Created,

    AlreadyExists,
}

public sealed record PlatformAdminBootstrapResult(PlatformAdminBootstrapStatus Status, string Email, string? TemporaryPassword);

public sealed class PlatformAdminBootstrapper(
    IPlatformBootstrapDbContext db,
    IPasswordHasher passwordHasher,
    ITotpSecretProtector totpProtector,
    TimeProvider timeProvider)
{
    public async Task<PlatformAdminBootstrapResult> CreateAsync(string email, string fullName, CancellationToken cancellationToken)
    {
        var normalized = EmailAddress.Normalize(email);
        if (await ExistsAsync(normalized, cancellationToken))
        {
            return new PlatformAdminBootstrapResult(PlatformAdminBootstrapStatus.AlreadyExists, normalized, null);
        }

        var temporaryPassword = TemporaryPassword.Generate();
        db.Users.Add(User.CreatePlatformAdmin(normalized, fullName, passwordHasher.Hash(temporaryPassword)));
        await db.SaveChangesAsync(cancellationToken);
        return new PlatformAdminBootstrapResult(PlatformAdminBootstrapStatus.Created, normalized, temporaryPassword);
    }

    public async Task<PlatformAdminBootstrapResult> EnsureWithKnownCredentialsAsync(
        string email,
        string fullName,
        string password,
        byte[] totpSecret,
        CancellationToken cancellationToken)
    {
        var normalized = EmailAddress.Normalize(email);
        if (await ExistsAsync(normalized, cancellationToken))
        {
            return new PlatformAdminBootstrapResult(PlatformAdminBootstrapStatus.AlreadyExists, normalized, null);
        }

        var admin = User.CreatePlatformAdmin(normalized, fullName, passwordHasher.Hash(password));
        admin.SetPassword(admin.PasswordHash, mustChangePassword: false);
        admin.StartTotpEnrollment(totpProtector.Protect(totpSecret, admin.Id));
        admin.CompleteTotpEnrollment(acceptedStep: 0, timeProvider.GetUtcNow());
        db.Users.Add(admin);
        await db.SaveChangesAsync(cancellationToken);
        return new PlatformAdminBootstrapResult(PlatformAdminBootstrapStatus.Created, normalized, null);
    }

    private Task<bool> ExistsAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(u => u.Email == normalizedEmail, cancellationToken);
}
