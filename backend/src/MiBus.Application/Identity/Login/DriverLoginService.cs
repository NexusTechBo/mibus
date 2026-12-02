using MiBus.Application.Identity.Login.Contracts;
using MiBus.Application.Platform;
using MiBus.Domain.Common;
using MiBus.Domain.Fleet;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Identity.Login;

public sealed class DriverLoginService(
    IPlatformDbContext db,
    IPasswordHasher passwordHasher,
    IAuthTokenIssuer tokenIssuer,
    RefreshTokenService refreshTokens,
    AuthAudit audit,
    LoginPolicyOptions policy,
    TimeProvider timeProvider)
{
    public async Task<AuthResult<DriverSessionResponse>> LoginAsync(DriverLoginRequest request, CancellationToken cancellationToken)
    {
        if (!TryNormalize(request, out var ci, out var deviceId, out var tenantSlug))
        {
            passwordHasher.Verify(null, request.Pin);
            return AuthError.InvalidCredentials;
        }

        var candidates = await db.Drivers
            .Join(db.Tenants, d => d.TenantId, t => t.Id, (driver, tenant) => new { Driver = driver, Tenant = tenant })
            .Where(c => c.Driver.Ci == ci && (tenantSlug == null || c.Tenant.Slug == tenantSlug))
            .ToListAsync(cancellationToken);

        var now = timeProvider.GetUtcNow();
        var unlocked = candidates.Where(c => !c.Driver.IsLockedOut(now)).ToList();
        if (unlocked.Count == 0)
        {
            passwordHasher.Verify(null, request.Pin);
            return AuthError.InvalidCredentials;
        }

        var matches = unlocked.Where(c => passwordHasher.Verify(c.Driver.PinHash, request.Pin)).ToList();
        if (matches.Count == 0)
        {
            foreach (var candidate in unlocked)
            {
                RegisterFailure(candidate.Driver, now);
            }

            await TrySaveAsync(cancellationToken);
            return AuthError.InvalidCredentials;
        }

        if (matches.Count > 1)
        {
            return AuthError.TenantSelectionRequired(
                [.. matches.Select(m => new DriverTenantOption(m.Tenant.Slug, m.Tenant.Name)).OrderBy(o => o.Name, StringComparer.CurrentCulture)]);
        }

        var (driver, tenant) = (matches[0].Driver, matches[0].Tenant);
        if (tenant.Status == TenantStatus.Suspended)
        {
            return AuthError.TenantSuspended;
        }

        if (driver.Status == DriverStatus.Suspended)
        {
            return AuthError.DriverSuspended;
        }

        if (driver.DeviceId is null)
        {
            driver.BindDevice(deviceId, request.DeviceModel, now);
            audit.ByDriver(driver, AuthAuditActions.DriverDeviceBound, new { deviceId = driver.DeviceId, deviceModel = driver.DeviceModel });
        }
        else if (!string.Equals(driver.DeviceId, deviceId, StringComparison.Ordinal))
        {
            return AuthError.DeviceNotLinked;
        }

        driver.RegisterSuccessfulLogin(now);
        var refreshToken = refreshTokens.StartFamily(TokenSubjectType.Driver, driver.Id, driver.TenantId, driver.DeviceId, driver.SecurityStamp);
        var session = Session(driver, tenant, refreshToken);
        return await TrySaveAsync(cancellationToken) ? session : AuthError.InvalidCredentials;
    }

    public async Task<AuthResult<DriverSessionResponse>> RefreshAsync(DriverRefreshRequest request, CancellationToken cancellationToken)
    {
        var deviceId = request.DeviceId.Trim();
        var presented = await refreshTokens.FindUsableAsync(request.RefreshToken, TokenSubjectType.Driver, deviceId, cancellationToken);
        if (presented is null)
        {
            return AuthError.InvalidRefreshToken;
        }

        var token = presented.Token;
        var subject = await db.Drivers.AsNoTracking()
            .Join(db.Tenants.AsNoTracking(), d => d.TenantId, t => t.Id, (driver, tenant) => new { Driver = driver, Tenant = tenant })
            .SingleOrDefaultAsync(c => c.Driver.Id == token.SubjectId, cancellationToken);

        if (subject is null
            || !string.Equals(token.DeviceId, deviceId, StringComparison.Ordinal)
            || !string.Equals(subject.Driver.DeviceId, token.DeviceId, StringComparison.Ordinal)
            || !string.Equals(subject.Driver.SecurityStamp, token.SecurityStamp, StringComparison.Ordinal)
            || subject.Driver.Status != DriverStatus.Active
            || subject.Tenant.Status != TenantStatus.Active)
        {
            await refreshTokens.RevokeFamilyAsync(token.FamilyId, cancellationToken);
            return AuthError.InvalidRefreshToken;
        }

        var rotated = await refreshTokens.RotateAsync(presented, cancellationToken);
        return rotated is null ? AuthError.InvalidRefreshToken : Session(subject.Driver, subject.Tenant, rotated);
    }

    public async Task LogoutAsync(DriverLogoutRequest request, CancellationToken cancellationToken)
    {
        var hash = OpaqueToken.Hash(request.RefreshToken);
        var familyId = await db.RefreshTokens
            .Where(t => t.TokenHash == hash && t.SubjectType == TokenSubjectType.Driver)
            .Select(t => (Guid?)t.FamilyId)
            .SingleOrDefaultAsync(cancellationToken);
        if (familyId is { } family)
        {
            await refreshTokens.RevokeFamilyAsync(family, cancellationToken);
        }
    }

    private DriverSessionResponse Session(Driver driver, Tenant tenant, IssuedToken refreshToken)
    {
        var accessToken = tokenIssuer.IssueDriverAccessToken(driver.Id, driver.TenantId, driver.DeviceId!);
        return new DriverSessionResponse(
            accessToken.Value,
            accessToken.ExpiresAt,
            refreshToken.Value,
            refreshToken.ExpiresAt,
            new DriverProfile(driver.Id, driver.FullName, new DriverTenant(tenant.Id, tenant.Name)));
    }

    private void RegisterFailure(Driver driver, DateTimeOffset now)
    {
        if (driver.RegisterFailedLogin(now, policy.MaxFailedAttempts, policy.LockoutDuration))
        {
            audit.BySystem(
                AuthAuditActions.DriverLockedOut,
                AuthAudit.DriverEntity,
                driver.Id,
                driver.TenantId,
                new { lockoutUntil = driver.LockoutUntil });
        }
    }

    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    private static bool TryNormalize(DriverLoginRequest request, out string ci, out string deviceId, out string? tenantSlug)
    {
        try
        {
            ci = FleetText.Ci(request.Ci);
            deviceId = Driver.NormalizeDeviceId(request.DeviceId);
            tenantSlug = string.IsNullOrWhiteSpace(request.TenantSlug) ? null : Tenant.NormalizeSlug(request.TenantSlug);
            return true;
        }
        catch (DomainException)
        {
            ci = deviceId = string.Empty;
            tenantSlug = null;
            return false;
        }
    }
}
