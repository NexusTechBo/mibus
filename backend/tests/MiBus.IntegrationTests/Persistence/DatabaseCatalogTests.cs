using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Database;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class DatabaseCatalogTests(PostgresFixture database)
{
    private static readonly string[] PlatformOnlyTables = ["refresh_tokens", "user_recovery_codes"];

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
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p') AND NOT c.relispartition
              AND NOT (c.relname = ANY (@platform_only))
              AND (c.relname = 'tenants'
                   OR EXISTS (SELECT 1 FROM pg_attribute a
                              WHERE a.attrelid = c.oid AND a.attname = 'tenant_id' AND NOT a.attisdropped))
            ORDER BY c.relname
            """);
        command.Parameters.AddWithValue("platform_only", PlatformOnlyTables);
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
            new HashSet<string>
            {
                "tenants", "lines", "users", "owners", "buses", "drivers", "audit_logs", "routes", "route_landmarks",
                "zones", "fare_tables", "fare_categories", "fare_rules", "shifts", "trips", "occupancy_reports", "positions",
                "alerts", "alert_settings",
            },
            tables.ToHashSet());
    }

    [Fact]
    public async Task PlatformOnlyTables_HaveForcedRlsOnlyPlatformPoliciesAndNoAppPrivileges()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT c.relname, c.relrowsecurity, c.relforcerowsecurity,
                   (SELECT count(*) FROM pg_policies p
                    WHERE p.schemaname = 'public' AND p.tablename = c.relname AND p.roles = ARRAY['mibus_platform']::name[]
                      AND p.qual = 'true' AND p.with_check = 'true'),
                   (SELECT count(*) FROM pg_policies p
                    WHERE p.schemaname = 'public' AND p.tablename = c.relname AND p.roles <> ARRAY['mibus_platform']::name[]),
                   has_table_privilege('mibus_app', c.oid, 'SELECT, INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER')
                       OR has_any_column_privilege('mibus_app', c.oid, 'SELECT, INSERT, UPDATE, REFERENCES'),
                   has_table_privilege('mibus_platform', c.oid, 'TRUNCATE, REFERENCES, TRIGGER')
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relname = ANY (@platform_only)
            ORDER BY c.relname
            """);
        command.Parameters.AddWithValue("platform_only", PlatformOnlyTables);
        var tables = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(_ct);
        while (await reader.ReadAsync(_ct))
        {
            var table = reader.GetString(0);
            tables.Add(table);
            Assert.True(reader.GetBoolean(1), $"{table} no tiene RLS habilitada.");
            Assert.True(reader.GetBoolean(2), $"{table} no tiene FORCE ROW LEVEL SECURITY.");
            Assert.Equal(1L, reader.GetInt64(3));
            Assert.Equal(0L, reader.GetInt64(4));
            Assert.False(reader.GetBoolean(5), $"mibus_app tiene privilegios sobre {table}.");
            Assert.False(reader.GetBoolean(6), $"mibus_platform tiene privilegios de más sobre {table}.");
        }

        Assert.Equal(PlatformOnlyTables, tables);
    }

    [Theory]
    [InlineData("refresh_tokens", "SELECT,INSERT,DELETE", "TRUNCATE,REFERENCES,TRIGGER", "replaced_by_id,revoked_at,rotated_at")]
    [InlineData("user_recovery_codes", "SELECT,INSERT,DELETE", "TRUNCATE,REFERENCES,TRIGGER", "used_at")]
    public async Task PlatformOnlyTables_GrantExactlyTheNeededPrivileges(
        string table,
        string granted,
        string denied,
        string updatableColumns)
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT (SELECT bool_and(has_table_privilege('mibus_platform', @table, p)) FROM unnest(@granted) AS p),
                   (SELECT bool_or(has_table_privilege('mibus_platform', @table, p)) FROM unnest(@denied) AS p),
                   (SELECT string_agg(a.attname, ',' ORDER BY a.attname)
                    FROM pg_attribute a
                    WHERE a.attrelid = @table::regclass AND a.attnum > 0 AND NOT a.attisdropped
                      AND has_column_privilege('mibus_platform', a.attrelid, a.attnum, 'UPDATE'))
            """);
        command.Parameters.AddWithValue("table", table);
        command.Parameters.AddWithValue("granted", granted.Split(','));
        command.Parameters.AddWithValue("denied", denied.Split(','));
        await using var reader = await command.ExecuteReaderAsync(_ct);
        await reader.ReadAsync(_ct);

        Assert.True(reader.GetBoolean(0), $"mibus_platform no tiene {granted} sobre {table}.");
        Assert.False(reader.GetBoolean(1), $"mibus_platform tiene alguno de {denied} sobre {table}.");
        Assert.Equal(updatableColumns, reader.GetString(2));
    }

    [Theory]
    [InlineData("SELECT count(*) FROM refresh_tokens")]
    [InlineData("SELECT count(*) FROM user_recovery_codes")]
    public async Task AppRole_PlatformOnlyTables_AreDenied(string sql)
    {
        await using var connection = await database.OpenAppConnectionAsync(Guid.NewGuid(), _ct);
        await using var command = new NpgsqlCommand(sql, connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteScalarAsync(_ct));

        Assert.Equal("42501", error.SqlState);
    }

    [Fact]
    public async Task NoPolicy_AppliesToPublic()
    {
        await using var command = database.Admin.CreateCommand(
            "SELECT schemaname || '.' || tablename || '.' || policyname FROM pg_policies WHERE 'public' = ANY (roles)");

        Assert.Empty(await ReadStringsAsync(command));
    }

    [Fact]
    public async Task AppPolicies_UseExactlyTheTenantPredicate()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT tablename, policyname, permissive, qual, with_check, roles::text[]
            FROM pg_policies
            WHERE 'mibus_app' = ANY (roles)
            """);
        await using var reader = await command.ExecuteReaderAsync(_ct);
        var count = 0;
        while (await reader.ReadAsync(_ct))
        {
            count++;
            var table = reader.GetString(0);
            var policy = $"{table}.{reader.GetString(1)}";
            var expected = table == "tenants" ? "(id = app_tenant_id())" : "(tenant_id = app_tenant_id())";
            string? qual = reader.IsDBNull(3) ? null : reader.GetString(3);
            string? withCheck = reader.IsDBNull(4) ? null : reader.GetString(4);

            Assert.True(reader.GetString(2) == "PERMISSIVE", $"{policy} debe ser PERMISSIVE.");
            Assert.Equal([DatabaseRoles.App], reader.GetFieldValue<string[]>(5));
            Assert.True(qual is not null || withCheck is not null, $"{policy} no tiene predicado.");
            Assert.True(qual is null || qual == expected, $"{policy} USING = {qual}");
            Assert.True(withCheck is null || withCheck == expected, $"{policy} WITH CHECK = {withCheck}");
        }

        Assert.True(count >= 8, $"Se esperaban al menos 8 políticas para mibus_app y hay {count}.");
    }

    [Theory]
    [InlineData(DatabaseRoles.App)]
    [InlineData(DatabaseRoles.Platform)]
    [InlineData(DatabaseRoles.Public)]
    public async Task RuntimeRoles_HaveNoPrivilegesOnTablesWithoutForcedRls(string role)
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT n.nspname || '.' || c.relname
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p')
              AND n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')
              AND NOT (c.relrowsecurity AND c.relforcerowsecurity)
              AND NOT (n.nspname = 'public' AND c.relname = 'spatial_ref_sys')
              AND (has_table_privilege(@role, c.oid, 'DELETE, TRUNCATE, TRIGGER')
                   OR has_any_column_privilege(@role, c.oid, 'SELECT, INSERT, UPDATE, REFERENCES'))
            ORDER BY 1
            """);
        command.Parameters.AddWithValue("role", role);

        Assert.Empty(await ReadStringsAsync(command));
    }

    [Fact]
    public async Task PlatformRole_CannotUpdateIdentityColumnsAnywhere()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT c.relname || '.' || a.attname
            FROM pg_attribute a
            JOIN pg_class c ON c.oid = a.attrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p') AND a.attnum > 0 AND NOT a.attisdropped
              AND a.attname IN ('id', 'tenant_id', 'role', 'email')
              AND has_column_privilege('mibus_platform', c.oid, a.attnum, 'UPDATE')
            """);

        Assert.Empty(await ReadStringsAsync(command));
    }

    [Theory]
    [InlineData(DatabaseRoles.App)]
    [InlineData(DatabaseRoles.Platform)]
    [InlineData(DatabaseRoles.Migrator)]
    [InlineData(DatabaseRoles.Public)]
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
    [InlineData(DatabaseRoles.Public)]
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
              AND c.relname IN ('tenants', 'lines', 'users', 'owners', 'buses', 'drivers', 'audit_logs',
                                'refresh_tokens', 'user_recovery_codes', 'routes', 'route_landmarks',
                                'zones', 'fare_tables', 'fare_categories', 'fare_rules',
                                'shifts', 'trips', 'occupancy_reports', 'positions', 'alerts', 'alert_settings')
              AND pg_get_userbyid(c.relowner) = 'mibus_migrator'
            """);

        Assert.Equal(21L, await command.ExecuteScalarAsync(_ct));
    }

    [Fact]
    public async Task AppRole_CreateTable_IsDenied()
    {
        await using var connection = await database.OpenAppConnectionAsync(null, _ct);
        await using var command = new NpgsqlCommand("CREATE TABLE intruder (id int)", connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal("42501", error.SqlState);
    }

    private async Task<List<string>> ReadStringsAsync(NpgsqlCommand command)
    {
        var values = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(_ct);
        while (await reader.ReadAsync(_ct))
        {
            values.Add(reader.GetString(0));
        }

        return values;
    }
}
