using MiBus.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MiBus.Infrastructure.Persistence.DesignTime;

internal sealed class MiBusDbContextFactory : IDesignTimeDbContextFactory<MiBusDbContext>
{
    public const string ConnectionStringVariable = "ConnectionStrings__Migrator";

    public const string DevelopmentConnectionString =
        "Host=localhost;Port=5432;Database=mibus;Username=mibus_migrator;Password=mibus_migrator_dev";

    public MiBusDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = DevelopmentConnectionString;
        }

        var dataSource = MiBusDataSources.Create(connectionString, "Migrator", "mibus-migrator");
        var builder = new DbContextOptionsBuilder<MiBusDbContext>();
        builder.UseMiBusNpgsql(dataSource);
        var options = builder.Options;
        return new MiBusDbContext(options, new NoTenantContext());
    }

    private sealed class NoTenantContext : ITenantContext
    {
        public Guid? TenantId => null;

        public bool IsResolved => false;
    }
}
