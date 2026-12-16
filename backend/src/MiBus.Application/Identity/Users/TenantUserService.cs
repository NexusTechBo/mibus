using MiBus.Application.Auditing;
using MiBus.Application.Common;
using MiBus.Application.Persistence;
using MiBus.Application.Tenancy;
using MiBus.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace MiBus.Application.Identity.Users;

public sealed class TenantUserService(
    IAppDbContext db,
    IRowLocks rowLocks,
    ITenantContext tenantContext,
    IPasswordHasher passwordHasher,
    ICurrentUser currentUser)
{
    public const string LastAdminMessage = "La central debe tener al menos un administrador activo.";
    public const string SelfChangeMessage = "No puede cambiar su propio rol ni deshabilitar su propia cuenta.";

    public Task<PagedResult<UserResponse>> ListAsync(string? q, PageRequest page, CancellationToken cancellationToken)
    {
        var term = RequestErrors.SearchTerm(q);
        var users = db.Users.AsNoTracking();
        if (term is not null)
        {
            users = users.Where(u => u.Email.Contains(term) || u.FullName.ToLower().Contains(term));
        }

        return users
            .OrderBy(u => u.FullName)
            .ThenBy(u => u.Id)
            .Select(u => new UserResponse(
                u.Id,
                u.Email,
                u.FullName,
                u.Role,
                u.Status,
                u.TotpEnabledAt != null,
                u.MustChangePassword,
                u.LastLoginAt,
                u.CreatedAt,
                u.UpdatedAt,
                EF.Property<uint>(u, ConcurrencyToken.Property)))
            .ToPagedResultAsync(page, cancellationToken);
    }

    public async Task<UserResponse?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var found = await db.Users.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new { User = u, Version = EF.Property<uint>(u, ConcurrencyToken.Property) })
            .SingleOrDefaultAsync(cancellationToken);
        return found is null ? null : UserResponse.From(found.User, found.Version);
    }

    public async Task<CreateUserResponse> CreateAsync(CreateUserRequest request, CancellationToken cancellationToken)
    {
        var temporaryPassword = TemporaryPassword.Generate();
        var user = User.CreateTenantUser(request.Email, request.FullName, request.Role, passwordHasher.Hash(temporaryPassword));
        db.Users.Add(user);
        Audit(AuditActions.UserCreated, user, new { email = user.Email, role = user.Role.ToString() });
        await db.SaveChangesAsync(cancellationToken);
        return new CreateUserResponse(UserResponse.From(user, db.VersionOf(user)), temporaryPassword);
    }

    public async Task<UserResponse?> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.TenantId
            ?? throw new InvalidOperationException("Editar un usuario requiere una central resuelta.");
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await rowLocks.LockUserWithActiveTenantAdminsAsync(tenantId, id, cancellationToken);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null)
        {
            return null;
        }

        db.ExpectVersion(user, request.Version);
        var changesRole = request.Role != user.Role;
        var changesStatus = request.Status != user.Status;
        if (user.Id == currentUser.UserId && (changesRole || changesStatus))
        {
            throw new ConflictException(SelfChangeMessage);
        }

        var removesActiveAdmin = user is { Role: UserRole.TenantAdmin, Status: UserStatus.Active }
            && (request.Role != UserRole.TenantAdmin || request.Status != UserStatus.Active);
        if (removesActiveAdmin && !await HasAnotherActiveAdminAsync(user.Id, cancellationToken))
        {
            throw new ConflictException(LastAdminMessage);
        }

        var previousName = user.FullName;
        user.Rename(request.FullName);
        if (!string.Equals(previousName, user.FullName, StringComparison.Ordinal))
        {
            Audit(AuditActions.UserUpdated, user, new { fullName = user.FullName });
        }

        if (changesRole)
        {
            var previous = user.Role;
            user.ChangeRole(request.Role);
            Audit(AuditActions.UserRoleChanged, user, new { from = previous.ToString(), to = user.Role.ToString() });
        }

        if (changesStatus)
        {
            if (request.Status == UserStatus.Disabled)
            {
                user.Disable();
                Audit(AuditActions.UserDisabled, user);
            }
            else
            {
                user.Enable();
                Audit(AuditActions.UserEnabled, user);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return UserResponse.From(user, db.VersionOf(user));
    }

    private Task<bool> HasAnotherActiveAdminAsync(Guid excludedUserId, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(
            u => u.Id != excludedUserId && u.Role == UserRole.TenantAdmin && u.Status == UserStatus.Active,
            cancellationToken);

    private void Audit(string action, User user, object? data = null) =>
        db.AuditLogs.Add(AuditTrail.ByUser(currentUser.UserId, action, AuditEntities.User, user.Id, data));
}
