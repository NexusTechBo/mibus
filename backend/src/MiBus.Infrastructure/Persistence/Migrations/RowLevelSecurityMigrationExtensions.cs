using Microsoft.EntityFrameworkCore.Migrations;

namespace MiBus.Infrastructure.Persistence.Migrations;

internal enum TenantTableAccess
{
    ReadWrite,

    AppendOnly,
}

internal enum PlatformTableAccess
{
    ReadUpdate,

    InsertOnly,
}

internal static class RowLevelSecurityMigrationExtensions
{
    private const string App = DatabaseRoles.App;
    private const string Platform = DatabaseRoles.Platform;
    private const string TenantMatches = $"tenant_id = {DatabaseRoles.TenantFunction}()";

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

    public static void GrantPlatformAccess(this MigrationBuilder migrationBuilder, string table, PlatformTableAccess access)
    {
        if (access == PlatformTableAccess.ReadUpdate)
        {
            migrationBuilder.Sql($"CREATE POLICY platform_access ON {table} TO {Platform} USING (true) WITH CHECK (true);");
            migrationBuilder.Sql($"GRANT SELECT, UPDATE ON {table} TO {Platform};");
            return;
        }

        migrationBuilder.Sql($"CREATE POLICY platform_insert ON {table} FOR INSERT TO {Platform} WITH CHECK (true);");
        migrationBuilder.Sql($"GRANT INSERT ON {table} TO {Platform};");
    }

    private static void ForceRls(this MigrationBuilder migrationBuilder, string table)
    {
        migrationBuilder.Sql($"ALTER TABLE {table} ENABLE ROW LEVEL SECURITY;");
        migrationBuilder.Sql($"ALTER TABLE {table} FORCE ROW LEVEL SECURITY;");
    }
}
