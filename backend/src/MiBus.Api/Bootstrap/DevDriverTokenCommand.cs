using System.Globalization;
using MiBus.Api.Auth;
using MiBus.Application.Identity.Login;
using MiBus.Application.Platform.Seeding;
using MiBus.Application.Tenancy;
using MiBus.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MiBus.Api.Bootstrap;

internal sealed record DevDriverTokenRequest(string? Ci, string TenantSlug, int Hours, bool All, string? OutPath);

internal static class DevDriverTokenCommand
{
    public const string Name = "dev-driver-token";
    public const int DefaultHours = 72;
    public const int MaxHours = 720;

    private const string Usage =
        "Uso: dotnet run --project backend/src/MiBus.Api -- dev-driver-token --ci <CI> [--tenant <slug>] [--hours <1-720>]\n" +
        "     dotnet run --project backend/src/MiBus.Api -- dev-driver-token --all --tenant <slug> --out <archivo> [--hours <1-720>]";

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

        if (!TryParse(args, out var request))
        {
            await error.WriteLineAsync(Usage);
            return 64;
        }

        var remote = CommandConnections.NonLocalHosts(builder.Configuration, "Platform", "App");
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
        builder.Services.AddScoped<CommandTenantContext>();
        builder.Services.AddScoped<ITenantContext>(provider => provider.GetRequiredService<CommandTenantContext>());
        builder.Services.AddScoped<LoadFleetDirectory>();
        await using var app = builder.Build();
        var issuer = new JwtTokenIssuer(
            Options.Create(new JwtOptions { SigningKey = jwt.SigningKey, AccessTokenLifetime = TimeSpan.FromHours(request.Hours) }),
            TimeProvider.System);
        try
        {
            return request.All
                ? await IssueAllAsync(app.Services, issuer, request, error)
                : await IssueOneAsync(app.Services, issuer, request, output, error);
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

    internal static bool TryParse(string[] args, out DevDriverTokenRequest request)
    {
        request = new DevDriverTokenRequest(null, DevelopmentSeeder.TenantSlug, DefaultHours, false, null);
        if (args.Length < 1)
        {
            return false;
        }

        string? ci = null;
        string? outPath = null;
        var tenantSlug = DevelopmentSeeder.TenantSlug;
        var hours = DefaultHours;
        var all = false;
        for (var i = 1; i < args.Length; i++)
        {
            if (args[i] == "--all")
            {
                all = true;
                continue;
            }

            if (i + 1 >= args.Length)
            {
                return false;
            }

            var value = args[++i];
            switch (args[i - 1])
            {
                case "--ci":
                    ci = value;
                    break;
                case "--tenant":
                    tenantSlug = value;
                    break;
                case "--out":
                    outPath = value;
                    break;
                case "--hours":
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out hours) || hours is < 1 or > MaxHours)
                    {
                        return false;
                    }

                    break;
                default:
                    return false;
            }
        }

        var valid = !string.IsNullOrWhiteSpace(tenantSlug)
            && (all
                ? ci is null && !string.IsNullOrWhiteSpace(outPath)
                : !string.IsNullOrWhiteSpace(ci) && outPath is null);
        request = new DevDriverTokenRequest(ci, tenantSlug, hours, all, outPath);
        return valid;
    }

    private static async Task<int> IssueOneAsync(
        IServiceProvider services,
        JwtTokenIssuer issuer,
        DevDriverTokenRequest request,
        TextWriter output,
        TextWriter error)
    {
        await using var scope = services.CreateAsyncScope();
        var driver = await scope.ServiceProvider.GetRequiredService<DevelopmentDriverAccess>()
            .PrepareAsync(request.Ci!, request.TenantSlug, CancellationToken.None);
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

    private static async Task<int> IssueAllAsync(
        IServiceProvider services,
        JwtTokenIssuer issuer,
        DevDriverTokenRequest request,
        TextWriter error)
    {
        IReadOnlyList<DevelopmentDriver> drivers;
        await using (var scope = services.CreateAsyncScope())
        {
            drivers = await scope.ServiceProvider.GetRequiredService<DevelopmentDriverAccess>()
                .PrepareAllAsync(request.TenantSlug, CancellationToken.None);
        }

        if (drivers.Count == 0)
        {
            await error.WriteLineAsync($"La central '{request.TenantSlug}' no tiene choferes activos.");
            return 1;
        }

        IReadOnlyList<Guid> buses;
        await using (var scope = services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<CommandTenantContext>().TenantId = drivers[0].TenantId;
            buses = await scope.ServiceProvider.GetRequiredService<LoadFleetDirectory>().ActiveBusesInOrderAsync(CancellationToken.None);
        }

        var pairs = drivers.Zip(buses).ToList();
        await using (var file = new StreamWriter(request.OutPath!, append: false))
        {
            foreach (var (driver, busId) in pairs)
            {
                var token = issuer.IssueDriverAccessToken(driver.DriverId, driver.TenantId, driver.DeviceId);
                await file.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{driver.Ci};{busId};{token.Value}"));
            }
        }

        await error.WriteLineAsync(
            $"{pairs.Count} JWT de chofer de DESARROLLO (central {request.TenantSlug}, válidos {request.Hours} h) escritos en " +
            $"{Path.GetFullPath(request.OutPath!)} con el formato ci;busId;jwt. Cada chofer se empareja con un bus en orden " +
            $"(línea e interno); {drivers.Count(d => d.DeviceBoundNow)} choferes quedaron vinculados a '{DevelopmentDriverAccess.DeviceId}'.");
        return 0;
    }
}

internal sealed class CommandTenantContext : ITenantContext
{
    public Guid? TenantId { get; set; }

    public bool IsResolved => TenantId.HasValue;
}
