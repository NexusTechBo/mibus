using System.Globalization;
using MiBus.Api.Bootstrap;
using MiBus.Application.Platform.Seeding;
using MiBus.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiBus.Api.Seeding;

internal static class LoadSeedCommand
{
    public const string Name = "seed-load";
    public const int DefaultBuses = LoadSeeder.MaxBuses;

    private const string Usage = "Uso: dotnet run --project backend/src/MiBus.Api -- seed-load [--buses <1-2000>]";

    public static bool IsRequested(string[] args) =>
        args.Length > 0 && string.Equals(args[0], Name, StringComparison.Ordinal);

    public static async Task<int> RunAsync(WebApplicationBuilder builder, string[] args, TextWriter output, TextWriter error)
    {
        if (!builder.Environment.IsDevelopment())
        {
            await error.WriteLineAsync(
                $"{Name} solo se puede ejecutar en Development (entorno actual: '{builder.Environment.EnvironmentName}').");
            return 2;
        }

        if (!TryParse(args, out var buses))
        {
            await error.WriteLineAsync(Usage);
            return 64;
        }

        var remote = CommandConnections.NonLocalHosts(builder.Configuration, "App", "Platform");
        if (remote.Count > 0)
        {
            await error.WriteLineAsync(
                $"{Name} solo se ejecuta contra una base local; estas conexiones apuntan a otro host: {string.Join("; ", remote)}.");
            return 3;
        }

        builder.Logging.ClearProviders();
        builder.Services.AddScoped<LoadSeeder>();
        builder.Services.AddScoped<ITenantContext>(_ => new LoadTenantContext());
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        try
        {
            var result = await scope.ServiceProvider.GetRequiredService<LoadSeeder>().RunAsync(buses, CancellationToken.None);
            await output.WriteLineAsync(result.TenantCreated
                ? $"Central '{LoadSeeder.TenantName}' ({LoadSeeder.TenantSlug}) creada."
                : $"La central '{LoadSeeder.TenantName}' ya existía.");
            await output.WriteLineAsync(
                $"{result.Lines} líneas ({result.LinesCreated} nuevas, con la ruta de la 105 publicada), {result.Buses} buses " +
                $"({result.BusesCreated} nuevos) y {result.DriversCreated} choferes nuevos (CI desde {LoadSeeder.Ci(1)}, PIN " +
                $"{LoadSeeder.Pin}, solo desarrollo).");
            await output.WriteLineAsync(
                $"Tokens: dotnet run --project backend/src/MiBus.Api -- dev-driver-token --tenant {LoadSeeder.TenantSlug} --all --hours 2 --out tokens-carga.txt");
            return 0;
        }
        catch (Exception exception) when (exception is InvalidOperationException or DbUpdateException or NpgsqlException)
        {
            await error.WriteLineAsync($"No se pudo ejecutar el seed de carga: {exception.Message}");
            await error.WriteLineAsync(exception.InnerException?.Message ?? string.Empty);
            return 1;
        }
    }

    internal static bool TryParse(string[] args, out int buses)
    {
        buses = DefaultBuses;
        if (args.Length == 1)
        {
            return true;
        }

        return args.Length == 3
            && args[1] == "--buses"
            && int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out buses)
            && buses is >= 1 and <= LoadSeeder.MaxBuses;
    }

    private sealed class LoadTenantContext : ITenantContext
    {
        public Guid? TenantId => LoadSeeder.TenantId;

        public bool IsResolved => true;
    }
}
