using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Auth;

/// <summary>Registro de autenticación y autorización de la Api.</summary>
internal static partial class AuthenticationSetup
{
    /// <summary>
    /// Registra <c>PocDevice</c> solo en Development; en otros entornos, un esquema que siempre responde 401.
    /// Agrega la política <see cref="DriverClaims.DriverPolicy"/>.
    /// </summary>
    public static IServiceCollection AddMiBusAuthentication(this IServiceCollection services, IHostEnvironment environment)
    {
        if (environment.IsDevelopment())
        {
            services.AddAuthentication(PocDeviceDefaults.Scheme)
                .AddScheme<PocDeviceAuthenticationOptions, PocDeviceAuthenticationHandler>(PocDeviceDefaults.Scheme, null);

            // Se lee del IConfiguration final (incluye lo que agregan las pruebas con WebApplicationFactory).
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

    /// <summary>
    /// Falla el arranque si <c>Poc:Devices</c> está configurado fuera de Development: esos tokens ficticios
    /// darían identidad de chofer a cualquiera.
    /// </summary>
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

    /// <summary>
    /// En Development, valida los dispositivos PoC al arrancar y avisa si algún token es corto: los de
    /// <c>appsettings.Development.json</c> sirven en local, pero con el túnel hay que reemplazarlos con user-secrets.
    /// </summary>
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
