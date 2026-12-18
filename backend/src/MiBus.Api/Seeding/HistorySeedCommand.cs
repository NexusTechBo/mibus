using System.Globalization;
using MiBus.Api.Bootstrap;
using MiBus.Application.Platform.Seeding;
using MiBus.Application.Tenancy;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiBus.Api.Seeding;

internal static class HistorySeedCommand
{
    public const string Name = "seed-history";

    private const string Usage = "Uso: dotnet run --project backend/src/MiBus.Api -- seed-history [--days <1-92>]";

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

        if (!TryParse(args, out var days))
        {
            await error.WriteLineAsync(Usage);
            return 64;
        }

        var remote = CommandConnections.NonLocalHosts(builder.Configuration, "App");
        if (remote.Count > 0)
        {
            await error.WriteLineAsync(
                $"{Name} solo se ejecuta contra una base local; estas conexiones apuntan a otro host: {string.Join("; ", remote)}.");
            return 3;
        }

        builder.Logging.ClearProviders();
        builder.Services.AddScoped<HistorySeeder>();
        builder.Services.AddScoped<ITenantContext>(_ => new HistoryTenantContext());
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        try
        {
            var result = await scope.ServiceProvider.GetRequiredService<HistorySeeder>().RunAsync(days, CancellationToken.None);
            await output.WriteLineAsync(
                $"Historial de '{DevelopmentSeeder.TenantName}' para los últimos {result.Days} días (sin hoy): {result.ShiftsCreated} " +
                $"turnos nuevos con {result.TripsCreated} vueltas medidas y {result.AlertsCreated} alertas cerradas.");
            if (result.BusesCreated + result.DriversCreated > 0)
            {
                await output.WriteLineAsync(
                    $"Se agregaron {result.BusesCreated} buses (internos 31 a 34) y {result.DriversCreated} choferes (CI 7000031 a " +
                    $"7000034, PIN {HistorySeeder.Pin}, solo desarrollo) a la línea 105.");
            }

            return 0;
        }
        catch (Exception exception) when (exception is InvalidOperationException or DbUpdateException or NpgsqlException)
        {
            await error.WriteLineAsync($"No se pudo crear el historial: {exception.Message}");
            await error.WriteLineAsync(exception.InnerException?.Message ?? string.Empty);
            return 1;
        }
    }

    internal static bool TryParse(string[] args, out int days)
    {
        days = HistorySeeder.DefaultDays;
        if (args.Length == 1)
        {
            return true;
        }

        return args.Length == 3
            && args[1] == "--days"
            && int.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out days)
            && days is >= 1 and <= HistorySeeder.MaxDays;
    }

    private sealed class HistoryTenantContext : ITenantContext
    {
        public Guid? TenantId => DevelopmentSeeder.TenantId;

        public bool IsResolved => true;
    }
}
