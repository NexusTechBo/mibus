using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Identity;
using MiBus.Application.Identity.Users;
using MiBus.Application.Persistence;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Platform;

public sealed class PlatformTenantService(
    IPlatformDbContext db,
    IPlatformRowLocks rowLocks,
    IPasswordHasher passwordHasher,
    ICurrentUser currentUser)
{
    public Task<PagedResult<TenantResponse>> ListAsync(string? q, PageRequest page, CancellationToken cancellationToken)
    {
        var term = RequestErrors.SearchTerm(q);
        var tenants = db.Tenants.AsNoTracking();
        if (term is not null)
        {
            tenants = tenants.Where(t => t.Name.ToLower().Contains(term) || t.Slug.Contains(term));
        }

        return tenants
            .OrderBy(t => t.Name)
            .ThenBy(t => t.Id)
            .Select(t => new TenantResponse(t.Id, t.Name, t.Slug, t.Status, t.CreatedAt, t.UpdatedAt, EF.Property<uint>(t, ConcurrencyToken.Property)))
            .ToPagedResultAsync(page, cancellationToken);
    }

    public async Task<TenantDetailResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == id)
            .Select(t => new { Tenant = t, Version = EF.Property<uint>(t, ConcurrencyToken.Property) })
            .SingleOrDefaultAsync(cancellationToken);
        if (found is null)
        {
            return null;
        }

        var tenant = found.Tenant;

        var admins = await db.Users.AsNoTracking()
            .Where(u => u.TenantId == id && u.Role == UserRole.TenantAdmin)
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Id)
            .Select(u => new TenantAdminSummary(u.Id, u.Email, u.FullName, u.Status, u.TotpEnabledAt != null))
            .ToListAsync(cancellationToken);
        return new TenantDetailResponse(tenant.Id, tenant.Name, tenant.Slug, tenant.Status, admins, tenant.CreatedAt, tenant.UpdatedAt, found.Version);
    }

    public async Task<CreateTenantResponse> CreateAsync(CreateTenantRequest request, CancellationToken cancellationToken)
    {
        var tenant = Tenant.Create(request.Name, request.Slug);
        db.Tenants.Add(tenant);
        db.AuditLogs.Add(AuditTrail.ByUser(
            currentUser.UserId,
            AuditActions.TenantCreated,
            AuditEntities.Tenant,
            tenant.Id,
            new { name = tenant.Name, slug = tenant.Slug }));
        var (admin, temporaryPassword) = AddAdmin(tenant.Id, request.Admin);
        await db.SaveChangesAsync(cancellationToken);
        return new CreateTenantResponse(ToResponse(tenant), UserResponse.From(admin, db.VersionOf(admin)), temporaryPassword);
    }

    public async Task<TenantResponse?> UpdateAsync(Guid id, UpdateTenantRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await rowLocks.LockTenantAsync(id, cancellationToken);
        var tenant = await db.Tenants.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (tenant is null)
        {
            return null;
        }

        db.ExpectVersion(tenant, request.Version);
        var previousName = tenant.Name;
        tenant.Rename(request.Name);
        if (!string.Equals(previousName, tenant.Name, StringComparison.Ordinal))
        {
            Audit(AuditActions.TenantUpdated, tenant, new { name = tenant.Name });
        }

        if (request.Status != tenant.Status)
        {
            if (request.Status == TenantStatus.Suspended)
            {
                tenant.Suspend();
                var signedOut = await RotateSecurityStampsAsync(tenant.Id, cancellationToken);
                Audit(AuditActions.TenantSuspended, tenant, signedOut);
            }
            else
            {
                tenant.Reactivate();
                Audit(AuditActions.TenantReactivated, tenant);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ToResponse(tenant);
    }

    public async Task<CreateUserResponse?> CreateAdminAsync(Guid tenantId, TenantAdminRequest request, CancellationToken cancellationToken)
    {
        if (!await db.Tenants.AnyAsync(t => t.Id == tenantId, cancellationToken))
        {
            return null;
        }

        var (admin, temporaryPassword) = AddAdmin(tenantId, request);
        await db.SaveChangesAsync(cancellationToken);
        return new CreateUserResponse(UserResponse.From(admin, db.VersionOf(admin)), temporaryPassword);
    }

    private (User Admin, string TemporaryPassword) AddAdmin(Guid tenantId, TenantAdminRequest request)
    {
        var temporaryPassword = TemporaryPassword.Generate();
        var admin = User.CreateTenantUser(
            request.Email,
            request.FullName,
            UserRole.TenantAdmin,
            passwordHasher.Hash(temporaryPassword),
            tenantId);
        db.Users.Add(admin);
        db.AuditLogs.Add(AuditTrail.ByUser(
            currentUser.UserId,
            AuditActions.UserCreated,
            AuditEntities.User,
            admin.Id,
            new { tenantId, email = admin.Email, role = admin.Role.ToString() }));
        return (admin, temporaryPassword);
    }

    private async Task<object> RotateSecurityStampsAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await rowLocks.LockTenantUsersAsync(tenantId, cancellationToken);
        var users = await db.Users.Where(u => u.TenantId == tenantId).ToListAsync(cancellationToken);
        var drivers = await db.Drivers.Where(d => d.TenantId == tenantId).ToListAsync(cancellationToken);
        users.ForEach(user => user.RotateSecurityStamp());
        drivers.ForEach(driver => driver.RotateSecurityStamp());
        return new { users = users.Count, drivers = drivers.Count };
    }

    private void Audit(string action, Tenant tenant, object? data = null) =>
        db.AuditLogs.Add(AuditTrail.ByUser(currentUser.UserId, action, AuditEntities.Tenant, tenant.Id, data));

    private TenantResponse ToResponse(Tenant tenant) =>
        new(tenant.Id, tenant.Name, tenant.Slug, tenant.Status, tenant.CreatedAt, tenant.UpdatedAt, db.VersionOf(tenant));
}
