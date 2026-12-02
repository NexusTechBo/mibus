using MiBus.IntegrationTests.Database;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class RowLevelSecurityTests(PostgresFixture database)
{
    private const string InsufficientPrivilege = "42501";

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    public static TheoryData<string> TenantTables => ["lines", "owners", "buses", "drivers", "users"];

    [Theory]
    [MemberData(nameof(TenantTables))]
    public async Task AppRole_WithTenantA_SeesOnlyTenantA(string table)
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var connection = await database.OpenAppConnectionAsync(a.TenantId, _ct);

        var rows = await TestData.ReadIdsAsync(connection, table, _ct);

        Assert.Contains(rows, row => row.Id == a.IdIn(table));
        Assert.DoesNotContain(rows, row => row.Id == b.IdIn(table));
        Assert.All(rows, row => Assert.Equal(a.TenantId, row.TenantId));
    }

    [Fact]
    public async Task AppRole_Tenants_SeesOnlyItsOwnTenant()
    {
        var a = await database.SeedTenantAsync(_ct);
        await database.SeedTenantAsync(_ct);
        await using var connection = await database.OpenAppConnectionAsync(a.TenantId, _ct);
        await using var command = new NpgsqlCommand("SELECT id FROM tenants", connection);

        var ids = new List<Guid>();
        await using (var reader = await command.ExecuteReaderAsync(_ct))
        {
            while (await reader.ReadAsync(_ct))
            {
                ids.Add(reader.GetGuid(0));
            }
        }

        Assert.Equal([a.TenantId], ids);
    }

    [Theory]
    [MemberData(nameof(TenantTables))]
    [InlineData("tenants")]
    [InlineData("audit_logs")]
    public async Task AppRole_WithoutTenant_SeesNothing(string table)
    {
        await database.SeedTenantAsync(_ct);
        await using var unset = await database.OpenAppConnectionAsync(null, _ct);
        await using var empty = await database.OpenAppConnectionAsync(null, _ct);
        await using (var reset = new NpgsqlCommand("SELECT set_config('app.tenant_id', '', false)", empty))
        {
            await reset.ExecuteNonQueryAsync(_ct);
        }

        Assert.Equal(0L, await CountAsync(unset, table));
        Assert.Equal(0L, await CountAsync(empty, table));
    }

    [Fact]
    public async Task AppRole_InsertForAnotherTenant_IsRejected()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var connection = await database.OpenAppConnectionAsync(a.TenantId, _ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO lines (id, tenant_id, code, name, color, active, created_at, updated_at)
            VALUES (@id, @tenant, '999', 'Intrusa', '#000000', true, now(), now())
            """, connection);
        command.Parameters.AddWithValue("id", Guid.CreateVersion7());
        command.Parameters.AddWithValue("tenant", b.TenantId);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal(InsufficientPrivilege, error.SqlState);
    }

    [Fact]
    public async Task AppRole_UpdateOrDeleteAnotherTenantsRow_AffectsNothing()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var connection = await database.OpenAppConnectionAsync(a.TenantId, _ct);

        await using var update = new NpgsqlCommand("UPDATE lines SET name = 'Hackeada' WHERE id = @id", connection);
        update.Parameters.AddWithValue("id", b.LineId);
        await using var delete = new NpgsqlCommand("DELETE FROM drivers WHERE id = @id", connection);
        delete.Parameters.AddWithValue("id", b.DriverId);

        Assert.Equal(0, await update.ExecuteNonQueryAsync(_ct));
        Assert.Equal(0, await delete.ExecuteNonQueryAsync(_ct));
        Assert.Equal("Cala Cala - La Cancha", await database.AdminScalarAsync<string>("SELECT name FROM lines WHERE id = @id", b.LineId, _ct));
        Assert.Equal(1L, await database.AdminScalarAsync<long>("SELECT count(*) FROM drivers WHERE id = @id", b.DriverId, _ct));
    }

    [Fact]
    public async Task AppRole_MovingOwnRowToAnotherTenant_IsRejected()
    {
        var a = await database.SeedTenantAsync(_ct);
        var b = await database.SeedTenantAsync(_ct);
        await using var connection = await database.OpenAppConnectionAsync(a.TenantId, _ct);
        await using var command = new NpgsqlCommand("UPDATE drivers SET tenant_id = @other WHERE id = @id", connection);
        command.Parameters.AddWithValue("other", b.TenantId);
        command.Parameters.AddWithValue("id", a.DriverId);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal(InsufficientPrivilege, error.SqlState);
        Assert.Equal(a.TenantId, await database.AdminScalarAsync<Guid>("SELECT tenant_id FROM drivers WHERE id = @id", a.DriverId, _ct));
    }

    [Fact]
    public async Task AppRole_AuditLogs_AreAppendOnly()
    {
        var a = await database.SeedTenantAsync(_ct);
        await using var connection = await database.OpenAppConnectionAsync(a.TenantId, _ct);
        var id = Guid.CreateVersion7();
        await using (var insert = new NpgsqlCommand("""
            INSERT INTO audit_logs (id, tenant_id, actor_type, actor_id, action, entity, entity_id, data, created_at)
            VALUES (@id, @tenant, 'User', @tenant, 'test', 'lines', NULL, '{"k":1}', now())
            """, connection))
        {
            insert.Parameters.AddWithValue("id", id);
            insert.Parameters.AddWithValue("tenant", a.TenantId);
            Assert.Equal(1, await insert.ExecuteNonQueryAsync(_ct));
        }

        await using var update = new NpgsqlCommand("UPDATE audit_logs SET action = 'x'", connection);
        await using var delete = new NpgsqlCommand("DELETE FROM audit_logs", connection);

        Assert.Equal(InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync(_ct))).SqlState);
        Assert.Equal(InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(() => delete.ExecuteNonQueryAsync(_ct))).SqlState);
    }

    private async Task<long> CountAsync(NpgsqlConnection connection, string table)
    {
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table}", connection);
        return (long)(await command.ExecuteScalarAsync(_ct))!;
    }
}
