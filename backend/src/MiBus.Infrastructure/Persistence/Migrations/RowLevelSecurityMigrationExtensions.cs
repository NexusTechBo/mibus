using Microsoft.EntityFrameworkCore.Migrations;

namespace MiBus.Infrastructure.Persistence.Migrations;

internal enum TenantTableAccess
{
    ReadWrite,

    AppendOnly,
}

[Flags]
internal enum PlatformTablePrivileges
{
    Select = 1,

    Insert = 2,

    Delete = 4,
}

internal static class RowLevelSecurityMigrationExtensions
{
    private const string App = DatabaseRoles.App;
    private const string Platform = DatabaseRoles.Platform;
    private const string Migrator = DatabaseRoles.Migrator;
    private const string PlatformAdminRow = "role = 'PlatformAdmin' AND tenant_id IS NULL";
    private const string TenantMatches = $"tenant_id = {DatabaseRoles.TenantFunction}()";
    private static readonly string[] ProtectedColumns = ["id", "tenant_id", "role", "email"];

    public static void CreateTenantFunction(this MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql($"""
            CREATE FUNCTION {DatabaseRoles.TenantFunction}() RETURNS uuid
            LANGUAGE sql STABLE
            AS $$ SELECT nullif(current_setting('{DatabaseRoles.TenantSetting}', true), '')::uuid $$;
            """);
        migrationBuilder.Sql($"GRANT EXECUTE ON FUNCTION {DatabaseRoles.TenantFunction}() TO {App};");
    }

    public static void DropTenantFunction(this MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql($"DROP FUNCTION IF EXISTS {DatabaseRoles.TenantFunction}();");

    public static void EnableTenantRls(
        this MigrationBuilder migrationBuilder,
        string table,
        TenantTableAccess access = TenantTableAccess.ReadWrite)
    {
        migrationBuilder.ForceRls(table);
        if (access == TenantTableAccess.ReadWrite)
        {
            migrationBuilder.Sql(
                $"CREATE POLICY tenant_isolation ON {table} TO {App} USING ({TenantMatches}) WITH CHECK ({TenantMatches});");
            migrationBuilder.Sql($"GRANT SELECT, INSERT, UPDATE, DELETE ON {table} TO {App};");
            return;
        }

        migrationBuilder.Sql($"CREATE POLICY tenant_isolation_select ON {table} FOR SELECT TO {App} USING ({TenantMatches});");
        migrationBuilder.Sql($"CREATE POLICY tenant_isolation_insert ON {table} FOR INSERT TO {App} WITH CHECK ({TenantMatches});");
        migrationBuilder.Sql($"GRANT SELECT, INSERT ON {table} TO {App};");
    }

    public static void EnableTenantSelfRls(this MigrationBuilder migrationBuilder, string table)
    {
        migrationBuilder.ForceRls(table);
        migrationBuilder.Sql(
            $"CREATE POLICY tenant_self ON {table} FOR SELECT TO {App} USING (id = {DatabaseRoles.TenantFunction}());");
        migrationBuilder.Sql($"GRANT SELECT ON {table} TO {App};");
    }

    public static void GrantPlatformReadUpdate(
        this MigrationBuilder migrationBuilder,
        string table,
        params string[] updatableColumns)
    {
        if (updatableColumns.Length == 0
            || updatableColumns.Any(column => ProtectedColumns.Contains(column, StringComparer.Ordinal)))
        {
            throw new ArgumentException(
                $"La plataforma solo puede actualizar columnas concretas y nunca {string.Join(", ", ProtectedColumns)}.",
                nameof(updatableColumns));
        }

        migrationBuilder.Sql($"CREATE POLICY platform_select ON {table} FOR SELECT TO {Platform} USING (true);");
        migrationBuilder.Sql($"CREATE POLICY platform_update ON {table} FOR UPDATE TO {Platform} USING (true) WITH CHECK (true);");
        migrationBuilder.Sql($"GRANT SELECT ON {table} TO {Platform};");
        migrationBuilder.Sql($"GRANT UPDATE ({string.Join(", ", updatableColumns)}) ON {table} TO {Platform};");
    }

    public static void GrantPlatformInsert(this MigrationBuilder migrationBuilder, string table, string withCheck = "true")
    {
        migrationBuilder.Sql($"CREATE POLICY platform_insert ON {table} FOR INSERT TO {Platform} WITH CHECK ({withCheck});");
        migrationBuilder.Sql($"GRANT INSERT ON {table} TO {Platform};");
    }

    public static void RevokePlatformInsert(this MigrationBuilder migrationBuilder, string table)
    {
        migrationBuilder.Sql($"REVOKE INSERT ON {table} FROM {Platform};");
        migrationBuilder.Sql($"DROP POLICY platform_insert ON {table};");
    }

    public static void EnablePlatformAdminBootstrap(this MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            $"CREATE POLICY migrator_platform_admin_select ON users FOR SELECT TO {Migrator} USING ({PlatformAdminRow});");
        migrationBuilder.Sql(
            $"CREATE POLICY migrator_platform_admin_insert ON users FOR INSERT TO {Migrator} WITH CHECK ({PlatformAdminRow});");
    }

    public static void DisablePlatformAdminBootstrap(this MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP POLICY migrator_platform_admin_insert ON users;");
        migrationBuilder.Sql("DROP POLICY migrator_platform_admin_select ON users;");
    }

    public static void EnablePlatformOnlyRls(
        this MigrationBuilder migrationBuilder,
        string table,
        PlatformTablePrivileges privileges,
        params string[] updatableColumns)
    {
        if (!privileges.HasFlag(PlatformTablePrivileges.Select)
            || updatableColumns.Any(column => ProtectedColumns.Contains(column, StringComparer.Ordinal)))
        {
            throw new ArgumentException(
                $"Una tabla de plataforma necesita SELECT y nunca permite actualizar {string.Join(", ", ProtectedColumns)}.",
                nameof(updatableColumns));
        }

        migrationBuilder.ForceRls(table);
        migrationBuilder.Sql($"CREATE POLICY platform_all ON {table} TO {Platform} USING (true) WITH CHECK (true);");

        var tablePrivileges = new List<string> { "SELECT" };
        if (privileges.HasFlag(PlatformTablePrivileges.Insert))
        {
            tablePrivileges.Add("INSERT");
        }

        if (privileges.HasFlag(PlatformTablePrivileges.Delete))
        {
            tablePrivileges.Add("DELETE");
        }

        migrationBuilder.Sql($"GRANT {string.Join(", ", tablePrivileges)} ON {table} TO {Platform};");
        if (updatableColumns.Length > 0)
        {
            migrationBuilder.Sql($"GRANT UPDATE ({string.Join(", ", updatableColumns)}) ON {table} TO {Platform};");
        }
    }

    private static void ForceRls(this MigrationBuilder migrationBuilder, string table)
    {
        migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
        migrationBuilder.Sql($"ALTER TABLE {table} FORCE ROW LEVEL SECURITY;");
    }
}
