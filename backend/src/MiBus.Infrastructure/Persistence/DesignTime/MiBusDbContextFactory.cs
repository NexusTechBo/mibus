using MiBus.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MiBus.Infrastructure.Persistence.DesignTime;

internal sealed class MiBusDbContextFactory : IDesignTimeDbContextFactory<MiBusDbContext>
{
    public const string ConnectionStringVariable = "ConnectionStrings__Migrator";

    public MiBusDbContext CreateDbContext(string[] args)
    {
        var connectionString = ResolveConnectionString(Environment.GetEnvironmentVariable);
        var dataSource = MiBusDataSources.Create(connectionString, "Migrator", "mibus-migrator");
        var builder = new DbContextOptionsBuilder<MiBusDbContext>();
        builder.UseMiBusNpgsql(dataSource);
        return new MiBusDbContext(builder.Options, new NoTenantContext());
    }

    public static string ResolveConnectionString(Func<string, string?> readVariable)
    {
        var connectionString = readVariable(ConnectionStringVariable);
        return string.IsNullOrWhiteSpace(connectionString)
            ? throw new InvalidOperationException(
                $"Defina la variable de entorno {ConnectionStringVariable} con la cadena de conexión del rol mibus_migrator. " +
                "En desarrollo: Host=localhost;Port=5432;Database=mibus;Username=mibus_migrator;" +
                "Password=<MIBUS_MIGRATOR_PASSWORD de infra/.env>")
            : connectionString;
    }

    private sealed class NoTenantContext : ITenantContext
    {
        public Guid? TenantId => null;

        public bool IsResolved => false;
    }
}
