using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Database;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class DatabaseCatalogTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryTenantTable_HasForcedRlsAndAnAppPolicy()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity,
                   EXISTS (SELECT 1 FROM pg_policies p
                           WHERE p.schemaname = 'public' AND p.tablename = c.relname AND 'mibus_app' = ANY (p.roles))
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p')
              AND (c.relname = 'tenants'
                   OR EXISTS (SELECT 1 FROM pg_attribute a
                              WHERE a.attrelid = c.oid AND a.attname = 'tenant_id' AND NOT a.attisdropped))
            ORDER BY c.relname
            """);
        var tables = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(_ct);
        while (await reader.ReadAsync(_ct))
        {
            var table = reader.GetString(0);
            tables.Add(table);
            Assert.True(reader.GetBoolean(1), $"{table} no tiene RLS habilitada.");
            Assert.True(reader.GetBoolean(2), $"{table} no tiene FORCE ROW LEVEL SECURITY.");
            Assert.True(reader.GetBoolean(3), $"{table} no tiene política para mibus_app.");
        }

        Assert.Superset(
            new HashSet<string> { "tenants", "lines", "users", "owners", "buses", "drivers", "audit_logs" },
            tables.ToHashSet());
    }

    [Theory]
    [InlineData(DatabaseRoles.App)]
    [InlineData(DatabaseRoles.Platform)]
    [InlineData(DatabaseRoles.Migrator)]
    public async Task RuntimeAndMigratorRoles_AreNotSuperusersAndDoNotBypassRls(string role)
    {
        await using var command = database.Admin.CreateCommand(
            "SELECT rolsuper, rolbypassrls FROM pg_roles WHERE rolname = @role");
        command.Parameters.AddWithValue("role", role);
        await using var reader = await command.ExecuteReaderAsync(_ct);

        Assert.True(await reader.ReadAsync(_ct), $"No existe el rol {role}.");
        Assert.False(reader.GetBoolean(0));
        Assert.False(reader.GetBoolean(1));
    }

    [Theory]
    [InlineData(DatabaseRoles.App)]
    [InlineData(DatabaseRoles.Platform)]
    public async Task RuntimeRoles_OwnNothingAndCannotCreate(string role)
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT (SELECT count(*) FROM pg_class WHERE relowner = r.oid),
                   has_schema_privilege(r.rolname, 'public', 'CREATE')
            FROM pg_roles r WHERE r.rolname = @role
            """);
        command.Parameters.AddWithValue("role", role);
        await using var reader = await command.ExecuteReaderAsync(_ct);
        await reader.ReadAsync(_ct);

        Assert.Equal(0L, reader.GetInt64(0));
        Assert.False(reader.GetBoolean(1));
    }

    [Fact]
    public async Task TenantTables_AreOwnedByTheMigrator()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT count(*) FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public'
              AND c.relname IN ('tenants', 'lines', 'users', 'owners', 'buses', 'drivers', 'audit_logs')
              AND pg_get_userbyid(c.relowner) = 'mibus_migrator'
            """);

        Assert.Equal(7L, await command.ExecuteScalarAsync(_ct));
    }

    [Fact]
    public async Task AppRole_CreateTable_IsDenied()
    {
        await using var connection = await database.OpenAppConnectionAsync(null, _ct);
        await using var command = new NpgsqlCommand("CREATE TABLE intruder (id int)", connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal("42501", error.SqlState);
    }
}
