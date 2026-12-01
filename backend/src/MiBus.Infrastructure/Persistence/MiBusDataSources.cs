using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiBus.Infrastructure.Persistence;

internal static class MiBusDataSources
{
    public const string AppKey = "App";
    public const string PlatformKey = "Platform";
    public const string AppApplicationName = "mibus-app";
    public const string PlatformApplicationName = "mibus-platform";

    public static NpgsqlDataSource Create(string? connectionString, string connectionName, string applicationName)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException($"Falta la cadena de conexión 'ConnectionStrings:{connectionName}'.");
        }

        var settings = new NpgsqlConnectionStringBuilder(connectionString) { ApplicationName = applicationName };
        if (settings.NoResetOnClose)
        {
            throw new InvalidOperationException(
                $"La cadena de conexión '{connectionName}' no puede usar 'No Reset On Close': " +
                "las conexiones del pool deben limpiar el estado de sesión (app.tenant_id) al devolverse.");
        }

        var builder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
        builder.UseNetTopologySuite();
        return builder.Build();
    }

    public static DbContextOptionsBuilder UseMiBusNpgsql(this DbContextOptionsBuilder options, NpgsqlDataSource dataSource) =>
        options
            .UseNpgsql(dataSource, npgsql => npgsql.UseNetTopologySuite())
            .UseSnakeCaseNamingConvention();
}
