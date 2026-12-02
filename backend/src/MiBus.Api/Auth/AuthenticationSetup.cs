using MiBus.Api.Tracking;
using MiBus.Application.Identity;
using MiBus.Domain.Identity;
using MiBus.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Auth;

internal static partial class AuthenticationSetup
{
    private const string TotpKeyMessage =
        "Auth:TotpEncryptionKey debe ser una clave de 256 bits (32 bytes) codificada en Base64. " +
        "Genere una con: openssl rand -base64 32";

    private const string AllowedOriginsMessage =
        "Configure Auth:AllowedOrigins con los orígenes del panel (por ejemplo https://panel.mibus.bo): " +
        "sin ellos se rechazarían todas las solicitudes con cookie.";

    public static IServiceCollection AddMiBusAuthentication(this IServiceCollection services, IHostEnvironment environment)
    {
        var allowPocDevices = environment.IsDevelopment();

        var jwt = services.AddOptions<JwtOptions>().BindConfiguration(JwtOptions.Section);
        var totp = services.AddOptions<TotpEncryptionOptions>().BindConfiguration(AuthSecurityOptions.Section);
        var security = services.AddOptions<AuthSecurityOptions>().BindConfiguration(AuthSecurityOptions.Section);
        if (!BuildTimeOpenApi.IsGeneratingDocument)
        {
            jwt.Validate(options => options.HasValidSigningKey(), JwtOptions.InvalidKeyMessage).ValidateOnStart();
            totp.Validate(options => TotpEncryptionOptions.TryDecodeKey(options.TotpEncryptionKey, out _), TotpKeyMessage).ValidateOnStart();
            if (!environment.IsDevelopment())
            {
                jwt.Validate(options => !DevelopmentAuthKeys.IsDevelopmentKey(options.SigningKey), DevelopmentKeyMessage("Auth:Jwt:SigningKey"));
                totp.Validate(
                    options => !DevelopmentAuthKeys.IsDevelopmentKey(options.TotpEncryptionKey),
                    DevelopmentKeyMessage("Auth:TotpEncryptionKey"));
                security.Validate(options => options.HasAllowedOrigins(), AllowedOriginsMessage).ValidateOnStart();
            }
        }

        services.AddSingleton<IAuthTokenIssuer, JwtTokenIssuer>();
        services.ConfigureOptions<ConfigureJwtBearer>();

        var authentication = services.AddAuthentication(AuthSchemes.Default)
            .AddPolicyScheme(AuthSchemes.Default, null, options =>
                options.ForwardDefaultSelector = context => SelectScheme(context, allowPocDevices))
            .AddJwtBearer(AuthSchemes.Bearer, _ => { });

        if (allowPocDevices)
        {
            authentication.AddScheme<PocDeviceAuthenticationOptions, PocDeviceAuthenticationHandler>(PocDeviceDefaults.Scheme, null);
            services.AddOptions<PocDeviceAuthenticationOptions>(PocDeviceDefaults.Scheme)
                .Configure<IConfiguration>((options, configuration) =>
                    configuration.GetSection(PocDeviceDefaults.DevicesSection).Bind(options.Devices));
        }

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthPolicies.Panel, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AuthClaimTypes.Audience, AuthAudiences.Panel)
                .RequireRole(nameof(UserRole.PlatformAdmin), nameof(UserRole.TenantAdmin), nameof(UserRole.TenantOperator)))
            .AddPolicy(AuthPolicies.Platform, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AuthClaimTypes.Audience, AuthAudiences.Panel)
                .RequireRole(nameof(UserRole.PlatformAdmin))
                .RequireAssertion(context => !context.User.HasClaim(claim => claim.Type == AuthClaimTypes.TenantId)))
            .AddPolicy(AuthPolicies.TenantStaff, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AuthClaimTypes.Audience, AuthAudiences.Panel)
                .RequireClaim(AuthClaimTypes.TenantId)
                .RequireRole(nameof(UserRole.TenantAdmin), nameof(UserRole.TenantOperator)))
            .AddPolicy(AuthPolicies.TenantAdmin, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AuthClaimTypes.Audience, AuthAudiences.Panel)
                .RequireClaim(AuthClaimTypes.TenantId)
                .RequireRole(nameof(UserRole.TenantAdmin)))
            .AddPolicy(AuthPolicies.Driver, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim(AuthClaimTypes.Audience, AuthAudiences.Driver)
                .RequireRole(DriverClaims.DriverRole));

        return services;
    }

    private static string DevelopmentKeyMessage(string key) =>
        $"{key} tiene la clave de desarrollo de appsettings.Development.json; genere una propia con: openssl rand -base64 32";

    internal static string SelectScheme(HttpContext context, bool allowPocDevices)
    {
        if (!allowPocDevices)
        {
            return AuthSchemes.Bearer;
        }

        var token = ReadBearerHeader(context.Request)
            ?? (IsHubRequest(context.Request) ? context.Request.Query["access_token"].ToString() : null);
        return string.IsNullOrWhiteSpace(token) || LooksLikeJwt(token) ? AuthSchemes.Bearer : PocDeviceDefaults.Scheme;
    }

    internal static bool LooksLikeJwt(string token) => token.Trim().Count(character => character == '.') == 2;

    internal static bool IsHubRequest(HttpRequest request) =>
        request.Path.StartsWithSegments(TrackingHub.Path, StringComparison.OrdinalIgnoreCase);

    private static string? ReadBearerHeader(HttpRequest request)
    {
        const string BearerPrefix = "Bearer ";
        string? authorization = request.Headers.Authorization;
        return !string.IsNullOrEmpty(authorization) && authorization.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase)
            ? authorization[BearerPrefix.Length..].Trim()
            : null;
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
        if (!app.Environment.IsDevelopment() || BuildTimeOpenApi.IsGeneratingDocument)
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

    private sealed class ConfigureJwtBearer(IOptions<JwtOptions> jwtOptions, TimeProvider timeProvider)
        : IConfigureNamedOptions<JwtBearerOptions>
    {
        public void Configure(string? name, JwtBearerOptions options)
        {
            if (!string.Equals(name, AuthSchemes.Bearer, StringComparison.Ordinal))
            {
                return;
            }

            options.MapInboundClaims = false;
            options.TokenValidationParameters = JwtTokenIssuer.ValidationParameters(
                jwtOptions.Value, timeProvider, AuthAudiences.Panel, AuthAudiences.Driver);
            options.Events = new JwtBearerEvents { OnMessageReceived = ReadTokenAsync };
        }

        public void Configure(JwtBearerOptions options) => Configure(Options.DefaultName, options);

        private static Task ReadTokenAsync(MessageReceivedContext context)
        {
            var request = context.Request;
            if (!string.IsNullOrEmpty(request.Headers.Authorization))
            {
                return Task.CompletedTask;
            }

            if (request.Cookies.TryGetValue(AuthCookies.AccessToken, out var cookie) && !string.IsNullOrWhiteSpace(cookie))
            {
                context.Token = cookie;
            }
            else if (IsHubRequest(request) && request.Query["access_token"].ToString() is { Length: > 0 } queryToken)
            {
                context.Token = queryToken;
            }

            return Task.CompletedTask;
        }
    }
}
