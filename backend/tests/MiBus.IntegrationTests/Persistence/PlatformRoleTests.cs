using MiBus.Application.Platform;
using MiBus.IntegrationTests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class PlatformRoleTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("buses")]
    [InlineData("owners")]
    [InlineData("lines")]
    public async Task PlatformRole_FleetTables_AreDenied(string table)
    {
        await using var connection = await database.OpenPlatformConnectionAsync(_ct);
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteScalarAsync(_ct));

        Assert.Equal("42501", error.SqlState);
    }

    [Theory]
    [InlineData("DELETE FROM users")]
    [InlineData("DELETE FROM drivers")]
    [InlineData("DELETE FROM tenants")]
    [InlineData("SELECT count(*) FROM audit_logs")]
    public async Task PlatformRole_OutsideItsGrants_IsDenied(string sql)
    {
        await using var connection = await database.OpenPlatformConnectionAsync(_ct);
        await using var command = new NpgsqlCommand(sql, connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal("42501", error.SqlState);
    }

    [Theory]
    [InlineData("users", "tenant_id", "@other")]
    [InlineData("users", "role", "'TenantOperator'")]
    [InlineData("users", "email", "'otro@test.bo'")]
    [InlineData("users", "id", "@other")]
    [InlineData("drivers", "tenant_id", "@other")]
    [InlineData("drivers", "status", "'Suspended'")]
    [InlineData("drivers", "ci", "'999'")]
    [InlineData("tenants", "id", "@other")]
    [InlineData("tenants", "slug", "'otro'")]
    public async Task PlatformRole_UpdatingProtectedColumns_IsDenied(string table, string column, string value)
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var connection = await database.OpenPlatformConnectionAsync(_ct);
        await using var command = new NpgsqlCommand($"UPDATE {table} SET {column} = {value} WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", a.IdIn(table));
        command.Parameters.AddWithValue("other", b.TenantId);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal("42501", error.SqlState);
    }

    [Theory]
    [InlineData("users", "failed_login_count = failed_login_count + 1, lockout_until = now(), updated_at = now()")]
    [InlineData("drivers", "device_id = 'device-x', device_bound_at = now(), security_stamp = 's2'")]
    [InlineData("tenants", "status = 'Suspended', name = 'Renombrada'")]
    public async Task PlatformRole_UpdatingAllowedColumns_Succeeds(string table, string assignments)
    {
        var a = await database.SeedTenantAsync(_ct);
        await using var connection = await database.OpenPlatformConnectionAsync(_ct);
        await using var command = new NpgsqlCommand($"UPDATE {table} SET {assignments} WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", a.IdIn(table));

        Assert.Equal(1, await command.ExecuteNonQueryAsync(_ct));
    }

    [Fact]
    public async Task PlatformContext_CanDisableAUser()
    {
        var a = await database.SeedTenantAsync(_ct);
        await using var services = database.CreateServices();
        await using (var scope = services.CreateAsyncScope())
        {
            var platform = scope.ServiceProvider.GetRequiredService<IPlatformDbContext>();
            var user = await platform.Users.SingleAsync(u => u.Id == a.UserId, _ct);
            user.Disable();
            await platform.SaveChangesAsync(_ct);
        }

        Assert.Equal("Disabled", await database.AdminScalarAsync<string>("SELECT status FROM users WHERE id = @id", a.UserId, _ct));
    }

    [Fact]
    public async Task PlatformContext_ReadsUsersAndDriversAcrossTenants()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var services = database.CreateServices();
        await using var scope = services.CreateAsyncScope();
        var platform = scope.ServiceProvider.GetRequiredService<IPlatformDbContext>();

        var users = await platform.Users.Where(u => u.Id == a.UserId || u.Id == b.UserId).CountAsync(_ct);
        var drivers = await platform.Drivers.Where(d => d.Id == a.DriverId || d.Id == b.DriverId).CountAsync(_ct);
        var tenants = await platform.Tenants.Where(t => t.Id == a.TenantId || t.Id == b.TenantId).CountAsync(_ct);

        Assert.Equal(2, users);
        Assert.Equal(2, drivers);
        Assert.Equal(2, tenants);
    }

    [Fact]
    public async Task PlatformRowLocks_LockATenantForUpdate()
    {
        var a = await database.SeedTenantAsync(_ct);
        await using var services = database.CreateServices();
        await using var scope = services.CreateAsyncScope();
        var platform = scope.ServiceProvider.GetRequiredService<IPlatformDbContext>();
        var rowLocks = scope.ServiceProvider.GetRequiredService<IPlatformRowLocks>();
        await using var transaction = await platform.Database.BeginTransactionAsync(_ct);

        await rowLocks.LockTenantAsync(a.TenantId, _ct);

        await using var other = await database.OpenPlatformConnectionAsync(_ct);
        await using var command = new NpgsqlCommand("SELECT 1 FROM tenants WHERE id = @id FOR UPDATE NOWAIT", other);
        command.Parameters.AddWithValue("id", a.TenantId);
        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteScalarAsync(_ct));
        Assert.Equal(PostgresErrorCodes.LockNotAvailable, error.SqlState);
        await transaction.RollbackAsync(_ct);
    }

    [Fact]
    public async Task PlatformRowLocks_LockTheUsersOfATenantForUpdate()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var services = database.CreateServices();
        await using var scope = services.CreateAsyncScope();
        var platform = scope.ServiceProvider.GetRequiredService<IPlatformDbContext>();
        var rowLocks = scope.ServiceProvider.GetRequiredService<IPlatformRowLocks>();
        await using var transaction = await platform.Database.BeginTransactionAsync(_ct);

        await rowLocks.LockTenantUsersAsync(a.TenantId, _ct);

        Assert.True(await IsUserLockedAsync(a.UserId));
        Assert.False(await IsUserLockedAsync(b.UserId));
        await transaction.RollbackAsync(_ct);
    }

    [Fact]
    public async Task PlatformRowLocks_OutsideATransaction_Throw()
    {
        var a = await database.SeedTenantAsync(_ct);
        await using var services = database.CreateServices();
        await using var scope = services.CreateAsyncScope();
        var rowLocks = scope.ServiceProvider.GetRequiredService<IPlatformRowLocks>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => rowLocks.LockTenantAsync(a.TenantId, _ct));
    }

    private async Task<bool> IsUserLockedAsync(Guid userId)
    {
        await using var other = await database.OpenPlatformConnectionAsync(_ct);
        await using var command = new NpgsqlCommand("SELECT 1 FROM users WHERE id = @id FOR UPDATE NOWAIT", other);
        command.Parameters.AddWithValue("id", userId);
        try
        {
            await command.ExecuteScalarAsync(_ct);
            return false;
        }
        catch (PostgresException error) when (error.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            return true;
        }
    }
}
