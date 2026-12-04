using System.Globalization;
using MiBus.Api.Auth;
using MiBus.Application.Identity.Login;
using MiBus.Application.Platform.Seeding;
using MiBus.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MiBus.Api.Bootstrap;

internal static class DevDriverTokenCommand
{
    public const string Name = "dev-driver-token";
    public const int DefaultHours = 72;
    public const int MaxHours = 720;

    private const string Usage =
        "Uso: dotnet run --project backend/src/MiBus.Api -- dev-driver-token --ci <CI> [--tenant <slug>] [--hours <1-720>]";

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

        if (!TryParse(args, out var ci, out var tenantSlug, out var hours))
        {
            await error.WriteLineAsync(Usage);
            return 64;
        }

        var remote = CommandConnections.NonLocalHosts(builder.Configuration, "Platform");
        if (remote.Count > 0)
        {
            await error.WriteLineAsync(
                $"{Name} solo se ejecuta contra una base local; esta conexión apunta a otro host: {string.Join("; ", remote)}.");
            return 3;
        }

        var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
        if (!jwt.HasValidSigningKey() || !DevelopmentAuthKeys.IsDevelopmentKey(jwt.SigningKey))
        {
            await error.WriteLineAsync(
                $"{Name} solo firma con la clave de desarrollo de appsettings.Development.json (Auth:Jwt:SigningKey); " +
                "quite la clave propia de user-secrets o variables de entorno para usarlo.");
            return 2;
        }

        builder.Logging.ClearProviders();
        builder.Services.TryAddScoped<AuthAudit>();
        builder.Services.AddScoped<DevelopmentDriverAccess>();
        await using var app = builder.Build();
        await using var scope = app.Services.CreateAsyncScope();
        try
        {
            var driver = await scope.ServiceProvider.GetRequiredService<DevelopmentDriverAccess>()
                .PrepareAsync(ci, tenantSlug, CancellationToken.None);
            var issuer = new JwtTokenIssuer(
                Options.Create(new JwtOptions { SigningKey = jwt.SigningKey, AccessTokenLifetime = TimeSpan.FromHours(hours) }),
                TimeProvider.System);
            var token = issuer.IssueDriverAccessToken(driver.DriverId, driver.TenantId, driver.DeviceId);

            await error.WriteLineAsync(
                $"JWT de chofer de DESARROLLO para {driver.FullName} (central {driver.TenantSlug}), " +
                $"válido hasta {token.ExpiresAt:yyyy-MM-dd HH:mm} UTC, dispositivo '{driver.DeviceId}'.");
            if (driver.DeviceBoundNow)
            {
                await error.WriteLineAsync(
                    $"El chofer no tenía celular vinculado: se vinculó '{driver.DeviceId}' (desvincúlelo desde el panel " +
                    "antes de iniciar sesión con un celular real).");
            }

            if (driver.UsesLinkedPhone)
            {
                await error.WriteLineAsync(
                    $"Atención: el chofer ya tiene vinculado el celular '{driver.DeviceId}'; el token usa ese device_id.");
            }

            await error.WriteLineAsync("Úselo como MIBUS_DEVICE_TOKEN en la app del chofer o como Authorization: Bearer en /driver/*.");
            await output.WriteLineAsync(token.Value);
            return 0;
        }
        catch (DomainException exception)
        {
            await error.WriteLineAsync(exception.Message);
            return 1;
        }
        catch (Exception exception) when (exception is DbUpdateException or NpgsqlException)
        {
            await error.WriteLineAsync($"No se pudo emitir el token: {exception.InnerException?.Message ?? exception.Message}");
            return 1;
        }
    }

    internal static bool TryParse(string[] args, out string ci, out string tenantSlug, out int hours)
    {
        ci = string.Empty;
        tenantSlug = DevelopmentSeeder.TenantSlug;
        hours = DefaultHours;
        if (args.Length < 1 || (args.Length - 1) % 2 != 0)
        {
            return false;
        }

        for (var i = 1; i < args.Length; i += 2)
        {
            switch (args[i])
            {
                case "--ci":
                    ci = args[i + 1];
                    break;
                case "--tenant":
                    tenantSlug = args[i + 1];
                    break;
                case "--hours":
                    if (!int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out hours) || hours is < 1 or > MaxHours)
                    {
                        return false;
                    }

                    break;
                default:
                    return false;
            }
        }

        return !string.IsNullOrWhiteSpace(ci) && !string.IsNullOrWhiteSpace(tenantSlug);
    }
}
