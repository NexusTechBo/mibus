using MiBus.Api.Bootstrap;
using MiBus.Application.Platform.Seeding;
using MiBus.Application.Tenancy;
using MiBus.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiBus.Api.Seeding;

internal static class SeedCommand
{
    public const string Name = "seed";

    public static bool IsRequested(string[] args) =>
        args.Length > 0 && string.Equals(args[0], Name, StringComparison.Ordinal);

    public static async Task<int> RunAsync(WebApplicationBuilder builder, TextWriter output, TextWriter error)
    {
        if (!builder.Environment.IsDevelopment())
        {
            await error.WriteLineAsync(
                $"El seed solo se puede ejecutar en Development (entorno actual: '{builder.Environment.EnvironmentName}').");
            return 2;
        }

        var remote = CommandConnections.NonLocalHosts(
            builder.Configuration,
            "App",
            "Platform",
            PlatformBootstrapServiceCollectionExtensions.ConnectionName);
        if (remote.Count > 0)
        {
            await error.WriteLineAsync(
                $"El seed solo se ejecuta contra una base local; estas conexiones apuntan a otro host: {string.Join("; ", remote)}.");
            return 3;
        }

        if (!CommandConnections.HasMigrator(builder.Configuration))
        {
            await error.WriteLineAsync("El seed crea el PlatformAdmin con el rol mibus_migrator. " + CommandConnections.MissingMigratorMessage);
            return 2;
        }

        builder.Services.AddPlatformBootstrapPersistence();
        builder.Services.AddScoped<DevelopmentSeeder>();
        builder.Services.AddScoped<ITenantContext>(_ => new SeedTenantContext());
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        try
        {
            var result = await scope.ServiceProvider.GetRequiredService<DevelopmentSeeder>().RunAsync(CancellationToken.None);
            await WriteResultAsync(output, result);
            return 0;
        }
        catch (Exception exception) when (exception is InvalidOperationException or DbUpdateException or NpgsqlException)
        {
            await error.WriteLineAsync($"No se pudo ejecutar el seed: {exception.Message}");
            await error.WriteLineAsync(exception.InnerException?.Message ?? string.Empty);
            return 1;
        }
    }

    private static async Task WriteResultAsync(TextWriter output, DevelopmentSeedResult result)
    {
        await output.WriteLineAsync(result.TenantCreated
            ? $"Central '{DevelopmentSeeder.TenantName}' ({DevelopmentSeeder.TenantId}) y sus usuarios creados."
            : $"La central '{DevelopmentSeeder.TenantName}' ya existía: no se cambiaron la central ni los usuarios.");
        await output.WriteLineAsync(result.PlatformAdminCreated
            ? $"PlatformAdmin {DevelopmentSeeder.PlatformAdminEmail} creado con el rol mibus_migrator."
            : $"El PlatformAdmin {DevelopmentSeeder.PlatformAdminEmail} ya existía: no se cambió.");
        await output.WriteLineAsync(result.FleetCreated
            ? "Línea 105, propietarios, buses y choferes creados."
            : "La línea 105 ya existía: no se cambió la flota.");
        await output.WriteLineAsync(result.RoutesCreated
            ? "Rutas de ida y vuelta de la línea 105 publicadas (trazado aproximado, solo para desarrollo)."
            : "La línea 105 ya tenía rutas: no se cambiaron.");
        await output.WriteLineAsync(result.ZonesCreated
            ? "Zonas Cochabamba (Cercado) y Quillacollo creadas (límites aproximados, solo para desarrollo)."
            : "Las zonas de desarrollo ya existían: no se cambiaron.");
        await output.WriteLineAsync(result.FaresCreated
            ? "Tarifa de la línea 105 publicada y vigente: Cercado Bs 3,00 y Cercado ↔ Quillacollo Bs 4,50 (Estudiante 50 %, Adulto mayor por definir)."
            : "La línea 105 ya tenía tarifas: no se cambiaron.");
        await output.WriteLineAsync(result.AlertSettingsCreated
            ? "Umbrales de alertas de la central creados con los valores por defecto (fuera de ruta 300 m · 3 min, detenido 10 min, sin señal 2 min)."
            : "La central ya tenía umbrales de alertas: no se cambiaron.");
        foreach (var warning in result.FareWarnings)
        {
            await output.WriteLineAsync($"  Advertencia de la tarifa ({warning.Code}): {warning.Message}");
        }
        await output.WriteLineAsync();
        await output.WriteLineAsync("Credenciales de DESARROLLO (no usar fuera de una máquina local):");
        foreach (var user in result.Users)
        {
            var totp = user.TotpSecret is null ? "sin TOTP (lo configura en su primer ingreso)" : $"TOTP {user.TotpSecret}";
            await output.WriteLineAsync($"  {user.Role,-15} {user.Email} / {user.Password} · {totp}");
        }

        foreach (var driver in result.Drivers)
        {
            await output.WriteLineAsync($"  Chofer          {driver.FullName}: CI {driver.Ci} / PIN {driver.Pin} (central {DevelopmentSeeder.TenantSlug})");
        }
    }

    private sealed class SeedTenantContext : ITenantContext
    {
        public Guid? TenantId => DevelopmentSeeder.TenantId;

        public bool IsResolved => true;
    }
}
