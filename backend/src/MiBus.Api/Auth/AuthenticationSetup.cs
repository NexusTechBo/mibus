using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Auth;

internal static partial class AuthenticationSetup
{
    public static IServiceCollection AddMiBusAuthentication(this IServiceCollection services, IHostEnvironment environment)
    {
        if (environment.IsDevelopment())
        {
            services.AddAuthentication(PocDeviceDefaults.Scheme)
                .AddScheme<PocDeviceAuthenticationOptions, PocDeviceAuthenticationHandler>(PocDeviceDefaults.Scheme, null);

            services.AddOptions<PocDeviceAuthenticationOptions>(PocDeviceDefaults.Scheme)
                .Configure<IConfiguration>((options, configuration) =>
                    configuration.GetSection(PocDeviceDefaults.DevicesSection).Bind(options.Devices));
        }
        else
        {
            services.AddAuthentication(NoAuthenticationHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, NoAuthenticationHandler>(NoAuthenticationHandler.SchemeName, null);
        }

        services.AddAuthorizationBuilder()
            .AddPolicy(DriverClaims.DriverPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(DriverClaims.DriverRole));

        return services;
    }

    public static void EnsurePocDevicesOnlyInDevelopment(IConfiguration configuration, IHostEnvironment environment)
    {
        if (!environment.IsDevelopment() && configuration.GetSection(PocDeviceDefaults.DevicesSection).Exists())
        {
            throw new InvalidOperationException(
                $"La configuración '{PocDeviceDefaults.DevicesSection}' solo se permite en el entorno Development " +
                $"(entorno actual: '{environment.EnvironmentName}'). El esquema de autenticación " +
                $"'{PocDeviceDefaults.Scheme}' es de la prueba de concepto del Hito 1; quite esa sección de la configuración.");
        }
    }

    public static void WarnAboutWeakPocTokens(WebApplication app)
    {
        if (!app.Environment.IsDevelopment())
        {
            return;
        }

        var options = app.Services.GetRequiredService<IOptionsMonitor<PocDeviceAuthenticationOptions>>()
            .Get(PocDeviceDefaults.Scheme);
        options.Validate();

        foreach (var device in options.Devices.Where(device => device.Token.Length < PocDeviceDefaults.MinTunnelTokenLength))
        {
            LogWeakToken(app.Logger, device.BusId, device.Token.Length, PocDeviceDefaults.MinTunnelTokenLength);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "El token PoC del bus {BusId} tiene {Length} caracteres (mínimo {MinLength}): no usar con el túnel. " +
            "Reemplácelo con dotnet user-secrets (Poc:Devices:<índice>:Token).")]
    private static partial void LogWeakToken(ILogger logger, Guid busId, int length, int minLength);
}
