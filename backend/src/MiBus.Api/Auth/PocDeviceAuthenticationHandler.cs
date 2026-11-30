using System.Security.Claims;
using System.Text.Encodings.Web;
using MiBus.Api.Tracking;
using MiBus.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace MiBus.Api.Auth;

/// <summary>Constantes del esquema <c>PocDevice</c>.</summary>
internal static class PocDeviceDefaults
{
    /// <summary>Nombre del esquema de autenticación.</summary>
    public const string Scheme = "PocDevice";

    /// <summary>Sección de configuración con los dispositivos (token → identidad).</summary>
    public const string DevicesSection = "Poc:Devices";
}

/// <summary>Opciones del esquema <c>PocDevice</c>: dispositivos ficticios indexados por token.</summary>
internal sealed class PocDeviceAuthenticationOptions : AuthenticationSchemeOptions
{
    /// <summary>Dispositivos configurados en <c>Poc:Devices</c>; la clave es el token.</summary>
    public Dictionary<string, PocDeviceOptions> Devices { get; } = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public override void Validate()
    {
        base.Validate();
        foreach (var (token, device) in Devices)
        {
            if (string.IsNullOrWhiteSpace(token)
                || device.TenantId == Guid.Empty
                || device.BusId == Guid.Empty
                || device.LineId == Guid.Empty
                || !Enum.IsDefined(device.Direction))
            {
                throw new InvalidOperationException(
                    $"El dispositivo '{token}' de '{PocDeviceDefaults.DevicesSection}' necesita TenantId, BusId, LineId y Direction válidos.");
            }
        }
    }
}

/// <summary>Identidad ficticia de un dispositivo de la PoC.</summary>
internal sealed class PocDeviceOptions
{
    public Guid TenantId { get; set; }

    public Guid BusId { get; set; }

    public Guid LineId { get; set; }

    public Direction Direction { get; set; }
}

/// <summary>
/// Autenticación de dispositivos de la PoC (solo Development). Lee <c>Authorization: Bearer &lt;token&gt;</c>
/// o, solo para <c>/hubs/tracking</c>, <c>?access_token=</c> (los navegadores no pueden poner cabeceras en
/// WebSockets). Mapea el token a los claims del chofer. En el Hito 2 se reemplaza por JWT con los mismos claims.
/// </summary>
internal sealed class PocDeviceAuthenticationHandler(
    IOptionsMonitor<PocDeviceAuthenticationOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<PocDeviceAuthenticationOptions>(options, logger, encoder)
{
    private const string BearerPrefix = "Bearer ";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = ReadToken();
        if (token is null)
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        if (!Options.Devices.TryGetValue(token, out var device))
        {
            return Task.FromResult(AuthenticateResult.Fail("Token de dispositivo no reconocido."));
        }

        Claim[] claims =
        [
            new(ClaimTypes.NameIdentifier, device.BusId.ToString()),
            new(DriverClaims.TenantId, device.TenantId.ToString()),
            new(DriverClaims.BusId, device.BusId.ToString()),
            new(DriverClaims.LineId, device.LineId.ToString()),
            new(DriverClaims.Direction, device.Direction.ToString()),
            new(ClaimTypes.Role, DriverClaims.DriverRole),
        ];
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.Append(HeaderNames.WWWAuthenticate, "Bearer");
        return base.HandleChallengeAsync(properties);
    }

    private string? ReadToken()
    {
        string? authorization = Request.Headers.Authorization;
        if (!string.IsNullOrEmpty(authorization))
        {
            return authorization.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase)
                ? NullIfBlank(authorization[BearerPrefix.Length..].Trim())
                : null;
        }

        if (Request.Path.StartsWithSegments(TrackingHub.Path, StringComparison.OrdinalIgnoreCase))
        {
            return NullIfBlank(Request.Query["access_token"].ToString());
        }

        return null;
    }

    private static string? NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
