using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using MiBus.Application.Tenancy;
using MiBus.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(MiBus.IntegrationTests.Database.PostgresFixture))]

namespace MiBus.IntegrationTests.Database;

public sealed class PostgresFixture : IAsyncLifetime
{
    private const string DatabaseName = "mibus";
    private const string AdminUser = "mibus_admin";
    private const string AdminPassword = "mibus_admin_test";
    private const string AppPassword = "mibus_app_test";
    private const string MigratorPassword = "mibus_migrator_test";
    private const string PlatformPassword = "mibus_platform_test";
    private const string PublicPassword = "mibus_public_test";
    private const string InitDirectory = "/docker-entrypoint-initdb.d/";

    private readonly PostgreSqlContainer _container = BuildContainer();
    private NpgsqlDataSource? _admin;

    public string AdminConnectionString => _container.GetConnectionString();

    public string AppConnectionString => ConnectionStringFor(DatabaseRoles.App, AppPassword);

    public string PlatformConnectionString => ConnectionStringFor(DatabaseRoles.Platform, PlatformPassword);

    public string MigratorConnectionString => ConnectionStringFor(DatabaseRoles.Migrator, MigratorPassword);

    public string PublicConnectionString => ConnectionStringFor(DatabaseRoles.Public, PublicPassword);

    public NpgsqlDataSource Admin => _admin ?? throw new InvalidOperationException("El contenedor no se inició.");

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        _admin = NpgsqlDataSource.Create(AdminConnectionString);

        await using var dataSource = MiBusDataSources.Create(MigratorConnectionString, "Migrator", "mibus-migrator");
        var options = new DbContextOptionsBuilder<MiBusDbContext>();
        options.UseMiBusNpgsql(dataSource);
        await using var context = new MiBusDbContext(options.Options, new TestTenantContext());
        await context.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_admin is not null)
        {
            await _admin.DisposeAsync();
        }

        await _container.DisposeAsync();
    }

    public string ConnectionStringFor(string user, string password) =>
        new NpgsqlConnectionStringBuilder(AdminConnectionString) { Username = user, Password = password }.ConnectionString;

    public ServiceProvider CreateServices(string? appConnectionString = null, Action<IServiceCollection>? configure = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:App"] = appConnectionString ?? AppConnectionString,
                ["ConnectionStrings:Platform"] = PlatformConnectionString,
                ["ConnectionStrings:Public"] = PublicConnectionString,
            })
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddScoped<TestTenantContext>();
        services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<TestTenantContext>());
        configure?.Invoke(services);
        services.AddMiBusPersistence();
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public async Task<NpgsqlConnection> OpenAppConnectionAsync(Guid? tenantId, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(AppConnectionString);
        await connection.OpenAsync(cancellationToken);
        if (tenantId is not null)
        {
            await using var command = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection);
            command.Parameters.AddWithValue("tenant", tenantId.Value.ToString());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        return connection;
    }

    public async Task<NpgsqlConnection> OpenPlatformConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(PlatformConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    public async Task<NpgsqlConnection> OpenPublicConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(PublicConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static PostgreSqlContainer BuildContainer()
    {
        var builder = new PostgreSqlBuilder(PostgisImage.Name)
            .WithDatabase(DatabaseName)
            .WithUsername(AdminUser)
            .WithPassword(AdminPassword)
            .WithEnvironment("MIBUS_APP_PASSWORD", AppPassword)
            .WithEnvironment("MIBUS_MIGRATOR_PASSWORD", MigratorPassword)
            .WithEnvironment("MIBUS_PLATFORM_PASSWORD", PlatformPassword)
            .WithEnvironment("MIBUS_PUBLIC_PASSWORD", PublicPassword)
            .WithResourceMapping([], FilePath.Of(InitDirectory + "10_postgis.sh"), 0, 0, Unix.FileMode644);

        foreach (var script in FindInitScripts())
        {
            var mode = script.Extension == ".sh" ? Unix.FileMode755 : Unix.FileMode644;
            builder = builder.WithResourceMapping(File.ReadAllBytes(script.FullName), FilePath.Of(InitDirectory + script.Name), 0, 0, mode);
        }

        return builder.Build();
    }

    private static IEnumerable<FileInfo> FindInitScripts()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var init = new DirectoryInfo(Path.Combine(directory.FullName, "infra", "postgres", "init"));
            if (init.Exists)
            {
                return init.EnumerateFiles().Where(file => file.Extension is ".sh" or ".sql").OrderBy(file => file.Name, StringComparer.Ordinal);
            }
        }

        throw new DirectoryNotFoundException("No se encontró infra/postgres/init en los directorios superiores.");
    }
}
