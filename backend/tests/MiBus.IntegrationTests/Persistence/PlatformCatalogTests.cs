using MiBus.IntegrationTests.Database;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class PlatformCatalogTests(PostgresFixture database)
{
    private const string PlatformAdminRow = "(((role)::text = 'PlatformAdmin'::text) AND (tenant_id IS NULL))";

    private static readonly string[] ExpectedPolicies =
    [
        "audit_logs|platform_insert|INSERT|mibus_platform||true",
        "drivers|platform_select|SELECT|mibus_platform|true|",
        "drivers|platform_update|UPDATE|mibus_platform|true|true",
        "refresh_tokens|platform_all|ALL|mibus_platform|true|true",
        "refresh_tokens|platform_purge_expired|DELETE|mibus_platform|(expires_at < (now() - '1 day'::interval))|",
        "tenants|platform_insert|INSERT|mibus_platform||((status)::text = 'Active'::text)",
        "tenants|platform_select|SELECT|mibus_platform|true|",
        "tenants|platform_update|UPDATE|mibus_platform|true|true",
        "user_recovery_codes|platform_all|ALL|mibus_platform|true|true",
        $"users|migrator_platform_admin_insert|INSERT|mibus_migrator||{PlatformAdminRow}",
        $"users|migrator_platform_admin_select|SELECT|mibus_migrator|{PlatformAdminRow}|",
        "users|platform_insert|INSERT|mibus_platform||(((role)::text <> 'PlatformAdmin'::text) AND (tenant_id IS NOT NULL))",
        "users|platform_select|SELECT|mibus_platform|true|",
        "users|platform_update|UPDATE|mibus_platform|true|true",
    ];

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task PlatformAndMigratorPolicies_AreExactlyTheExpectedOnes()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT tablename || '|' || policyname || '|' || cmd || '|' || array_to_string(roles, ',') || '|'
                   || coalesce(qual, '') || '|' || coalesce(with_check, '')
            FROM pg_policies
            WHERE schemaname = 'public' AND roles && ARRAY['mibus_platform', 'mibus_migrator']::name[]
            ORDER BY tablename, policyname
            """);
        var policies = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(_ct))
        {
            while (await reader.ReadAsync(_ct))
            {
                policies.Add(reader.GetString(0));
            }
        }

        Assert.Equal(ExpectedPolicies, policies);
    }

    [Fact]
    public async Task AllPolicies_ArePermissive_ExceptTheRefreshTokenPurgeLimit()
    {
        await using var command = database.Admin.CreateCommand(
            "SELECT tablename || '.' || policyname FROM pg_policies WHERE schemaname = 'public' AND permissive <> 'PERMISSIVE'");
        var restrictive = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(_ct);
        while (await reader.ReadAsync(_ct))
        {
            restrictive.Add(reader.GetString(0));
        }

        Assert.Equal(["refresh_tokens.platform_purge_expired"], restrictive);
    }

    [Theory]
    [InlineData("tenants", "SELECT,INSERT", "UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER", "name,status,updated_at")]
    [InlineData(
        "users",
        "SELECT,INSERT",
        "UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER",
        "failed_login_count,full_name,last_login_at,lockout_until,must_change_password,password_hash,security_stamp,status," +
        "totp_enabled_at,totp_last_step,totp_secret_enc,updated_at")]
    [InlineData(
        "drivers",
        "SELECT",
        "INSERT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER",
        "device_bound_at,device_id,device_model,failed_login_count,last_login_at,lockout_until,pin_hash,security_stamp,updated_at")]
    [InlineData("audit_logs", "INSERT", "SELECT,UPDATE,DELETE,TRUNCATE,REFERENCES,TRIGGER", "")]
    public async Task PlatformRole_HasExactlyTheNeededPrivileges(string table, string granted, string denied, string updatableColumns)
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT (SELECT bool_and(has_table_privilege('mibus_platform', @table, p)) FROM unnest(@granted) AS p),
                   (SELECT bool_or(has_table_privilege('mibus_platform', @table, p)) FROM unnest(@denied) AS p),
                   coalesce((SELECT string_agg(a.attname, ',' ORDER BY a.attname)
                             FROM pg_attribute a
                             WHERE a.attrelid = @table::regclass AND a.attnum > 0 AND NOT a.attisdropped
                               AND has_column_privilege('mibus_platform', a.attrelid, a.attnum, 'UPDATE')), '')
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

    [Fact]
    public async Task PlatformRole_CannotInsertPlatformAdmins()
    {
        await using var connection = await database.OpenPlatformConnectionAsync(_ct);
        await using var command = InsertUser(connection, tenantId: null, role: "PlatformAdmin");

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal("42501", error.SqlState);
    }

    [Fact]
    public async Task PlatformRole_CannotInsertSuspendedTenants_ButCanInsertTenantUsers()
    {
        var tenant = await database.SeedTenantAsync(_ct);
        await using var connection = await database.OpenPlatformConnectionAsync(_ct);
        await using var suspended = new NpgsqlCommand("""
            INSERT INTO tenants (id, name, slug, status, created_at, updated_at)
            VALUES (gen_random_uuid(), 'Suspendida', 'suspendida-' || substr(md5(random()::text), 1, 8), 'Suspended', now(), now())
            """, connection);
        await using var tenantUser = InsertUser(connection, tenant.TenantId, "TenantOperator");

        var error = await Assert.ThrowsAsync<PostgresException>(() => suspended.ExecuteNonQueryAsync(_ct));

        Assert.Equal("42501", error.SqlState);
        Assert.Equal(1, await tenantUser.ExecuteNonQueryAsync(_ct));
    }

    [Fact]
    public async Task MigratorRole_OnlyInsertsAndSeesPlatformAdmins()
    {
        var tenant = await database.SeedTenantAsync(_ct);
        await using var connection = new NpgsqlConnection(database.MigratorConnectionString);
        await connection.OpenAsync(_ct);
        await using var tenantUser = InsertUser(connection, tenant.TenantId, "TenantAdmin");
        await using var platformAdmin = InsertUser(connection, tenantId: null, role: "PlatformAdmin");
        await using var visibleTenantUsers = new NpgsqlCommand("SELECT count(*) FROM users WHERE tenant_id IS NOT NULL", connection);
        await using var drivers = new NpgsqlCommand("SELECT count(*) FROM drivers", connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => tenantUser.ExecuteNonQueryAsync(_ct));

        Assert.Equal("42501", error.SqlState);
        Assert.Equal(1, await platformAdmin.ExecuteNonQueryAsync(_ct));
        Assert.Equal(0L, await visibleTenantUsers.ExecuteScalarAsync(_ct));
        Assert.Equal(0L, await drivers.ExecuteScalarAsync(_ct));
    }

    private static NpgsqlCommand InsertUser(NpgsqlConnection connection, Guid? tenantId, string role)
    {
        var command = new NpgsqlCommand("""
            INSERT INTO users (id, tenant_id, email, full_name, password_hash, must_change_password, role, status,
                failed_login_count, security_stamp, created_at, updated_at)
            VALUES (gen_random_uuid(), @tenant, @email, 'Intento', 'hash', true, @role, 'Active', 0, 'stamp', now(), now())
            """, connection);
        command.Parameters.AddWithValue("tenant", tenantId is { } id ? id : DBNull.Value);
        command.Parameters.AddWithValue("email", $"i{TestData.Unique().ToLowerInvariant()}@test.bo");
        command.Parameters.AddWithValue("role", role);
        return command;
    }
}
