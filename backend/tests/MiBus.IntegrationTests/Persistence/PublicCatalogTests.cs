using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class PublicCatalogTests(PostgresFixture database)
{
    private static readonly string[] TenantTables =
    [
        "alert_settings", "alerts", "audit_logs", "buses", "drivers", "fare_categories", "fare_rules", "fare_tables", "lines", "occupancy_reports", "owners",
        "positions", "route_landmarks", "routes", "shifts", "tenants", "trips", "users", "zones",
    ];

    private static readonly string[] PlatformOnlyTables = ["refresh_tokens", "user_recovery_codes"];

    private static readonly string[] SystemTables = ["__EFMigrationsHistory", "spatial_ref_sys"];

    private static readonly string[] PublicReadTables =
        ["fare_categories", "fare_rules", "fare_tables", "lines", "route_landmarks", "routes", "tenants", "zones"];

    private static readonly string[] PublicMappedTables =
        ["fare_categories", "fare_rules", "fare_tables", "lines", "route_landmarks", "routes", "tenants"];

    private static readonly string[] ExpectedPublicPolicies =
    [
        "fare_categories|public_read|SELECT|mibus_public|(EXISTS ( SELECT 1 FROM fare_tables t WHERE (t.id = fare_categories.fare_table_id)))|",
        "fare_rules|public_read|SELECT|mibus_public|(EXISTS ( SELECT 1 FROM fare_tables t WHERE (t.id = fare_rules.fare_table_id)))|",
        "fare_tables|public_read|SELECT|mibus_public|(((status)::text = 'Published'::text) AND (EXISTS ( SELECT 1 FROM lines l WHERE (l.id = fare_tables.line_id))))|",
        "lines|public_read|SELECT|mibus_public|(active AND (EXISTS ( SELECT 1 FROM tenants t WHERE (t.id = lines.tenant_id))))|",
        "route_landmarks|public_read|SELECT|mibus_public|(EXISTS ( SELECT 1 FROM routes r WHERE (r.id = route_landmarks.route_id)))|",
        "routes|public_read|SELECT|mibus_public|(((status)::text = 'Published'::text) AND (EXISTS ( SELECT 1 FROM lines l WHERE (l.id = routes.line_id))))|",
        "tenants|public_read|SELECT|mibus_public|((status)::text = 'Active'::text)|",
        "zones|public_read|SELECT|mibus_public|((EXISTS ( SELECT 1 FROM fare_rules r WHERE (r.origin_zone_id = zones.id))) OR (EXISTS ( SELECT 1 FROM fare_rules r WHERE (r.destination_zone_id = zones.id))))|",
    ];

    private static readonly Dictionary<string, string> ExpectedReadableColumns = new(StringComparer.Ordinal)
    {
        ["fare_categories"] = "calculation,category,discount_percent,fare_table_id,id",
        ["fare_rules"] = "amount_cents,category,destination_zone_id,destination_zone_name,fare_table_id,id,origin_zone_id,origin_zone_name",
        ["fare_tables"] = "effective_from,id,line_id,status,version",
        ["lines"] = "active,code,color,id,name,tenant_id",
        ["route_landmarks"] = "geom,id,name,progress_m,route_id",
        ["routes"] = "direction,display_geom,id,length_m,line_id,published_at,status,version",
        ["spatial_ref_sys"] = "auth_name,auth_srid,proj4text,srid,srtext",
        ["tenants"] = "id,name",
        ["zones"] = "geom,id,name",
    };

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task EveryTableInPublic_IsATenantPlatformOrSystemTable()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT c.relname FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p', 'm', 'f') AND NOT c.relispartition
            ORDER BY c.relname COLLATE "C"
            """);

        var tables = await ReadStringsAsync(command);

        Assert.Equal([.. TenantTables.Concat(PlatformOnlyTables).Concat(SystemTables).Order(StringComparer.Ordinal)], tables);
    }

    [Fact]
    public async Task TenantTables_AreExactlyTheTablesWithTenantId_AndAllHaveForcedRlsWithAnAppPolicy()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT c.relname,
                   c.relrowsecurity AND c.relforcerowsecurity,
                   EXISTS (SELECT 1 FROM pg_policies p WHERE p.schemaname = 'public' AND p.tablename = c.relname
                           AND p.roles = ARRAY['mibus_app']::name[])
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p') AND NOT c.relispartition AND NOT (c.relname = ANY (@platform_only))
              AND (c.relname = 'tenants' OR EXISTS (SELECT 1 FROM pg_attribute a
                   WHERE a.attrelid = c.oid AND a.attname = 'tenant_id' AND NOT a.attisdropped))
            ORDER BY c.relname COLLATE "C"
            """);
        command.Parameters.AddWithValue("platform_only", PlatformOnlyTables);
        var tables = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(_ct);
        while (await reader.ReadAsync(_ct))
        {
            var table = reader.GetString(0);
            tables.Add(table);
            Assert.True(reader.GetBoolean(1), $"{table} no tiene RLS habilitada y forzada.");
            Assert.True(reader.GetBoolean(2), $"{table} no tiene una política para mibus_app.");
        }

        Assert.Equal(TenantTables, tables);
    }

    [Fact]
    public async Task PublicPolicies_AreExactlySelectOnlyForThePublicRole()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT tablename || '|' || policyname || '|' || cmd || '|' || array_to_string(roles, ',') || '|'
                   || regexp_replace(coalesce(qual, ''), '\s+', ' ', 'g') || '|' || coalesce(with_check, '')
            FROM pg_policies
            WHERE schemaname = 'public' AND (roles && ARRAY['mibus_public']::name[] OR policyname = 'public_read')
            ORDER BY tablename COLLATE "C", policyname
            """);

        Assert.Equal(ExpectedPublicPolicies, await ReadStringsAsync(command));
    }

    [Fact]
    public async Task PublicRole_ReadsExactlyThePublicColumns()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT c.relname, string_agg(a.attname, ',' ORDER BY a.attname COLLATE "C")
            FROM pg_attribute a
            JOIN pg_class c ON c.oid = a.attrelid
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind IN ('r', 'p', 'm') AND a.attnum > 0 AND NOT a.attisdropped
              AND has_column_privilege('mibus_public', c.oid, a.attnum, 'SELECT')
            GROUP BY c.relname
            ORDER BY c.relname COLLATE "C"
            """);
        var readable = new Dictionary<string, string>(StringComparer.Ordinal);
        await using (var reader = await command.ExecuteReaderAsync(_ct))
        {
            while (await reader.ReadAsync(_ct))
            {
                readable[reader.GetString(0)] = reader.GetString(1);
            }
        }

        Assert.Equal(ExpectedReadableColumns, readable);
    }

    [Fact]
    public async Task PublicRole_HasNoWritePrivilegesAnywhere()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT n.nspname || '.' || c.relname
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p', 'v', 'm', 'S')
              AND n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')
              AND (has_table_privilege('mibus_public', c.oid, 'INSERT, UPDATE, DELETE, TRUNCATE, REFERENCES, TRIGGER')
                   OR has_any_column_privilege('mibus_public', c.oid, 'INSERT, UPDATE, REFERENCES'))
            ORDER BY 1
            """);

        Assert.Empty(await ReadStringsAsync(command));
    }

    [Fact]
    public async Task PublicReadTables_AreTheOnlyTablesWithPublicPolicies()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT DISTINCT tablename FROM pg_policies
            WHERE schemaname = 'public' AND 'mibus_public' = ANY (roles)
            ORDER BY tablename
            """);

        Assert.Equal(PublicReadTables, await ReadStringsAsync(command));
    }

    [Fact]
    public async Task PublicRole_HasAConnectionLimitAStatementTimeoutAndNoTemporaryTables()
    {
        await using var command = database.Admin.CreateCommand("""
            SELECT r.rolname || '|' || r.rolconnlimit || '|' || coalesce(array_to_string(r.rolconfig, ','), '') || '|'
                   || has_database_privilege(r.rolname, current_database(), 'TEMPORARY')
            FROM pg_roles r
            WHERE r.rolname LIKE 'mibus\_%'
            ORDER BY r.rolname
            """);

        Assert.Equal(
            [
                "mibus_admin|-1||true",
                "mibus_app|-1||true",
                "mibus_migrator|-1||true",
                "mibus_platform|-1||true",
                "mibus_public|50|statement_timeout=2s|false",
            ],
            await ReadStringsAsync(command));
    }

    [Fact]
    public async Task PublicRole_CannotCreateTemporaryTables()
    {
        await using var connection = await database.OpenPublicConnectionAsync(_ct);
        await using var command = new NpgsqlCommand("CREATE TEMP TABLE intruder (id int)", connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal("42501", error.SqlState);
    }

    [Theory]
    [InlineData("SELECT count(*) FROM buses")]
    [InlineData("SELECT count(*) FROM drivers")]
    [InlineData("SELECT count(*) FROM owners")]
    [InlineData("SELECT count(*) FROM users")]
    [InlineData("SELECT count(*) FROM audit_logs")]
    [InlineData("SELECT count(*) FROM refresh_tokens")]
    [InlineData("SELECT count(*) FROM user_recovery_codes")]
    [InlineData("SELECT count(*) FROM \"__EFMigrationsHistory\"")]
    [InlineData("SELECT published_by FROM routes")]
    [InlineData("SELECT geom FROM routes")]
    [InlineData("SELECT status FROM tenants")]
    [InlineData("SELECT slug FROM tenants")]
    [InlineData("SELECT tenant_id FROM route_landmarks")]
    [InlineData("SELECT published_by FROM fare_tables")]
    [InlineData("SELECT tenant_id FROM fare_tables")]
    [InlineData("SELECT tenant_id FROM fare_rules")]
    [InlineData("SELECT created_at FROM fare_categories")]
    [InlineData("SELECT status FROM zones")]
    [InlineData("SELECT tenant_id FROM zones")]
    public async Task PublicRole_ReadingPrivateData_IsDenied(string sql)
    {
        await using var connection = await database.OpenPublicConnectionAsync(_ct);
        await using var command = new NpgsqlCommand(sql, connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteScalarAsync(_ct));

        Assert.Equal("42501", error.SqlState);
    }

    [Fact]
    public async Task PublicDbContext_MapsOnlyColumnsThePublicRoleCanRead()
    {
        await using var services = database.CreateServices();
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<PublicDbContext>();

        var mapped = PublicDbContext.MappedColumns(context);

        Assert.Equal(PublicMappedTables, mapped.Keys.Order(StringComparer.Ordinal));
        Assert.Subset(PublicReadTables.ToHashSet(), PublicMappedTables.ToHashSet());
        foreach (var (table, columns) in mapped)
        {
            var readable = ExpectedReadableColumns[table].Split(',');
            Assert.All(columns, column => Assert.Contains(column, readable));
        }

        Assert.Throws<InvalidOperationException>(() => context.SaveChanges());
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync(_ct));
        Assert.Equal(
            "mibus-public",
            new NpgsqlConnectionStringBuilder(context.Database.GetDbConnection().ConnectionString).ApplicationName);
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
