using MiBus.Api.Tracking;
using MiBus.Application.Identity;
using MiBus.Domain.Identity;
using MiBus.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Auth;

internal static class AuthenticationSetup
{
    private const string TotpKeyMessage =
        "Auth:TotpEncryptionKey debe ser una clave de 256 bits (32 bytes) codificada en Base64. " +
        "Genere una con: openssl rand -base64 32";

    private const string AllowedOriginsMessage =
        "Configure Auth:AllowedOrigins con los orígenes del panel (por ejemplo https://panel.mibus.bo): " +
        "sin ellos se rechazarían todas las solicitudes con cookie.";

    public static IServiceCollection AddMiBusAuthentication(this IServiceCollection services, IHostEnvironment environment)
    {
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

        services.AddAuthentication(AuthSchemes.Bearer).AddJwtBearer(AuthSchemes.Bearer, _ => { });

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
                .RequireClaim(AuthClaimTypes.TenantId)
                .RequireClaim(AuthClaimTypes.DriverId)
                .RequireRole(DriverClaims.DriverRole));

        return services;
    }

    private static string DevelopmentKeyMessage(string key) =>
        $"{key} tiene la clave de desarrollo de appsettings.Development.json; genere una propia con: openssl rand -base64 32";

    internal static bool IsHubRequest(HttpRequest request) =>
        request.Path.StartsWithSegments(TrackingHub.Path, StringComparison.OrdinalIgnoreCase);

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
