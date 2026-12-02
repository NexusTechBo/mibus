using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiBus.Infrastructure.Persistence;

internal static class MiBusDataSources
{
    public const string AppKey = "App";
    public const string PlatformKey = "Platform";
    public const string PublicKey = "Public";
    public const string AppApplicationName = "mibus-app";
    public const string PlatformApplicationName = "mibus-platform";
    public const string PublicApplicationName = "mibus-public";
    public const string BootstrapApplicationName = "mibus-bootstrap";

    public static NpgsqlDataSource Create(string? connectionString, string connectionName, string applicationName)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException($"Falta la cadena de conexión 'ConnectionStrings:{connectionName}'.");
        }

        if (UsesMultiplexing(connectionString))
        {
            throw new InvalidOperationException(
                $"La cadena de conexión '{connectionName}' no puede usar 'Multiplexing': " +
                "comparte conexiones físicas entre comandos y rompe el aislamiento por app.tenant_id.");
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

    private static bool UsesMultiplexing(string connectionString)
    {
        var raw = new DbConnectionStringBuilder { ConnectionString = connectionString };
        return raw.TryGetValue("Multiplexing", out var value)
            && !string.Equals(value?.ToString()?.Trim(), "false", StringComparison.OrdinalIgnoreCase);
    }

    public static DbContextOptionsBuilder UseMiBusNpgsql(this DbContextOptionsBuilder options, NpgsqlDataSource dataSource) =>
        options
            .UseNpgsql(dataSource, npgsql => npgsql.UseNetTopologySuite())
            .UseSnakeCaseNamingConvention();
}
