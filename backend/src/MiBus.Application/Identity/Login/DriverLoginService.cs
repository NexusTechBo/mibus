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
    LoginAttempts attempts,
    TimeProvider timeProvider)
{
    public async Task<AuthResult<DriverSessionResponse>> LoginAsync(DriverLoginRequest request, CancellationToken cancellationToken)
    {
        if (!TryNormalize(request, out var ci, out var deviceId, out var tenantSlug))
        {
            passwordHasher.Verify(null, request.Pin);
            return AuthError.InvalidCredentials;
        }

        var candidates = await db.Drivers.AsNoTracking()
            .Join(db.Tenants.AsNoTracking(), d => d.TenantId, t => t.Id, (driver, tenant) => new { Driver = driver, Tenant = tenant })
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
                await attempts.RegisterDriverFailureAsync(candidate.Driver.Id, candidate.Driver.TenantId, cancellationToken);
            }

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

        if (driver.DeviceId is not null && !string.Equals(driver.DeviceId, deviceId, StringComparison.Ordinal))
        {
            return AuthError.DeviceNotLinked;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var securityStamp = driver.SecurityStamp;
        if (driver.DeviceId is null)
        {
            var binding = await BindFirstDeviceAsync(driver, deviceId, request.DeviceModel, now, cancellationToken);
            if (binding is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return AuthError.DeviceNotLinked;
            }

            securityStamp = binding.Value.SecurityStamp;
            if (binding.Value.BoundNow)
            {
                audit.ByDriver(driver, AuthAuditActions.DriverDeviceBound, new { deviceId, deviceModel = binding.Value.DeviceModel });
            }
        }

        if (!await attempts.TryCompleteDriverSignInAsync(driver.Id, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return AuthError.InvalidCredentials;
        }

        var refreshToken = refreshTokens.StartFamily(TokenSubjectType.Driver, driver.Id, driver.TenantId, deviceId, securityStamp);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Session(driver, tenant, deviceId, refreshToken);
    }

    public async Task<AuthResult<DriverSessionResponse>> RefreshAsync(DriverRefreshRequest request, CancellationToken cancellationToken)
    {
        var deviceId = request.DeviceId.Trim();
        var lookup = await refreshTokens.FindUsableAsync(request.RefreshToken, TokenSubjectType.Driver, deviceId, cancellationToken);
        if (lookup.Error is { } lookupError)
        {
            return lookupError;
        }

        var presented = lookup.Value!;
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
        return rotated.Error is { } rotationError
            ? rotationError
            : Session(subject.Driver, subject.Tenant, deviceId, rotated.Value!);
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

    private DriverSessionResponse Session(Driver driver, Tenant tenant, string deviceId, IssuedToken refreshToken)
    {
        var accessToken = tokenIssuer.IssueDriverAccessToken(driver.Id, driver.TenantId, deviceId);
        return new DriverSessionResponse(
            accessToken.Value,
            accessToken.ExpiresAt,
            refreshToken.Value,
            refreshToken.ExpiresAt,
            new DriverProfile(driver.Id, driver.FullName, new DriverTenant(tenant.Id, tenant.Name)));
    }

    private async Task<(string SecurityStamp, string? DeviceModel, bool BoundNow)?> BindFirstDeviceAsync(
        Driver driver,
        string deviceId,
        string? deviceModel,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var model = DomainText.OptionalName(deviceModel, Driver.DeviceModelMaxLength, "el modelo del dispositivo");
        var stamp = Domain.Common.SecurityStamp.New();
        DateTimeOffset? boundAt = now;
        var bound = await db.Drivers
            .Where(d => d.Id == driver.Id && d.DeviceId == null)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(d => d.DeviceId, deviceId)
                    .SetProperty(d => d.DeviceModel, model)
                    .SetProperty(d => d.DeviceBoundAt, boundAt)
                    .SetProperty(d => d.SecurityStamp, stamp)
                    .SetProperty(d => d.UpdatedAt, now),
                cancellationToken);
        if (bound == 1)
        {
            return (stamp, model, true);
        }

        var current = await db.Drivers
            .Where(d => d.Id == driver.Id)
            .Select(d => new { d.DeviceId, d.DeviceModel, d.SecurityStamp })
            .SingleAsync(cancellationToken);
        return string.Equals(current.DeviceId, deviceId, StringComparison.Ordinal)
            ? (current.SecurityStamp, current.DeviceModel, false)
            : null;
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
