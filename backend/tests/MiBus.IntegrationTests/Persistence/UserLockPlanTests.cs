using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class UserLockPlanTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task LockingTheEditedUserAndTheActiveAdmins_UnderRls_UsesAnIndexOnUsers()
    {
        await database.PrepareUserPlansAsync(_ct);
        var tenant = await database.CreateTenantAsync(_ct);
        await using var connection = await database.OpenAppConnectionAsync(tenant.Id, _ct);
        await using var explain = QueryPlans.Command(connection, RowLocks.UserWithActiveTenantAdminsQuery(tenant.Id, Guid.CreateVersion7()));

        var plan = await QueryPlans.ExplainAsync(explain, _ct, QueryPlans.NoSeqScan);

        QueryPlans.AssertIndexAccess(plan, "users", "ix_users_tenant_id", "pk_users");
        Assert.Contains("LockRows", plan, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LockingTheEditedUserAndTheActiveAdmins_LocksOnlyThoseRowsOfTheTenant()
    {
        await using var api = new IdentityApiFactory(database);
        var tenant = await database.CreateTenantAsync(_ct);
        var activeAdmin = await api.CreateUserAsync(tenant.Id, _ct, "TenantAdmin");
        var edited = await api.CreateUserAsync(tenant.Id, _ct, "TenantOperator");
        var bystander = await api.CreateUserAsync(tenant.Id, _ct, "TenantOperator");
        var disabledAdmin = await api.CreateUserAsync(tenant.Id, _ct, "TenantAdmin");
        var foreignAdmin = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct, "TenantAdmin");
        await database.ExecuteAsync("UPDATE users SET status = 'Disabled' WHERE id = @id", disabledAdmin.Id, _ct);
        await using var connection = await database.OpenAppConnectionAsync(tenant.Id, _ct);
        await using var transaction = await connection.BeginTransactionAsync(_ct);
        await using (var lockRows = QueryPlans.Command(connection, RowLocks.UserWithActiveTenantAdminsQuery(tenant.Id, edited.Id)))
        {
            lockRows.Transaction = transaction;
            await lockRows.ExecuteNonQueryAsync(_ct);
        }

        Assert.True(await IsLockedAsync(activeAdmin.Id));
        Assert.True(await IsLockedAsync(edited.Id));
        Assert.False(await IsLockedAsync(bystander.Id));
        Assert.False(await IsLockedAsync(disabledAdmin.Id));
        Assert.False(await IsLockedAsync(foreignAdmin.Id));
        await transaction.RollbackAsync(_ct);
    }

    private async Task<bool> IsLockedAsync(Guid userId)
    {
        await using var command = database.Admin.CreateCommand("SELECT id FROM users WHERE id = @id FOR UPDATE NOWAIT");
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
