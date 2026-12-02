using MiBus.Infrastructure.Persistence;
using Npgsql;

namespace MiBus.Api.Bootstrap;

internal static class CommandConnections
{
    public static readonly string MissingMigratorMessage =
        $"Defina ConnectionStrings__{PlatformBootstrapServiceCollectionExtensions.ConnectionName} con la cadena de conexión del rol " +
        "mibus_migrator (la misma que usa dotnet ef). En desarrollo: Host=localhost;Port=5432;Database=mibus;" +
        "Username=mibus_migrator;Password=<MIBUS_MIGRATOR_PASSWORD de infra/.env>";

    private static readonly HashSet<string> LocalHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "localhost",
        "127.0.0.1",
        "::1",
        "[::1]",
        "host.docker.internal",
    };

    public static bool HasMigrator(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration.GetConnectionString(PlatformBootstrapServiceCollectionExtensions.ConnectionName));

    public static IReadOnlyList<string> NonLocalHosts(IConfiguration configuration, params string[] connectionNames)
    {
        var offending = new List<string>();
        foreach (var name in connectionNames)
        {
            var connectionString = configuration.GetConnectionString(name);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                continue;
            }

            var hosts = new NpgsqlConnectionStringBuilder(connectionString).Host?
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
            if (hosts.Length == 0 || hosts.Any(host => !LocalHosts.Contains(StripPort(host))))
            {
                offending.Add($"{name} ({string.Join(", ", hosts)})");
            }
        }

        return offending;
    }

    private static string StripPort(string host)
    {
        if (host.StartsWith('['))
        {
            var end = host.IndexOf(']', StringComparison.Ordinal);
            return end > 0 ? host[..(end + 1)] : host;
        }

        var colon = host.IndexOf(':', StringComparison.Ordinal);
        return colon > 0 && host.IndexOf(':', colon + 1) < 0 ? host[..colon] : host;
    }
}
