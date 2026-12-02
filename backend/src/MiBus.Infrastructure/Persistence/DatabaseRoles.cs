namespace MiBus.Infrastructure.Persistence;

public static class DatabaseRoles
{
    public const string App = "mibus_app";

    public const string Platform = "mibus_platform";

    public const string Migrator = "mibus_migrator";

    public const string Public = "mibus_public";

    public const string TenantSetting = "app.tenant_id";

    public const string TenantFunction = "app_tenant_id";
}
