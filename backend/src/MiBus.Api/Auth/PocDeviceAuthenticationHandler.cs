using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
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

    /// <summary>Sección de configuración con la lista de dispositivos.</summary>
    public const string DevicesSection = "Poc:Devices";

    /// <summary>Largo mínimo recomendado de un token para exponer la Api por el túnel.</summary>
    public const int MinTunnelTokenLength = 32;
}

/// <summary>Opciones del esquema <c>PocDevice</c>.</summary>
internal sealed class PocDeviceAuthenticationOptions : AuthenticationSchemeOptions
{
    /// <summary>
    /// Dispositivos de <c>Poc:Devices</c>. Es una lista (no un diccionario por token) para que un secreto
    /// <c>Poc:Devices:0:Token</c> reemplace el token de ese dispositivo en vez de agregar otro.
    /// </summary>
    public List<PocDeviceOptions> Devices { get; } = [];

    /// <inheritdoc />
    public override void Validate()
    {
        base.Validate();
        for (var i = 0; i < Devices.Count; i++)
        {
            var device = Devices[i];
            if (string.IsNullOrWhiteSpace(device.Token)
                || device.TenantId == Guid.Empty
                || device.BusId == Guid.Empty
                || device.LineId == Guid.Empty
                || !Enum.IsDefined(device.Direction))
            {
                throw new InvalidOperationException(
                    $"El dispositivo {i} de '{PocDeviceDefaults.DevicesSection}' necesita Token, TenantId, BusId, LineId y Direction válidos.");
            }
        }

        if (Devices.Select(device => device.Token).Distinct(StringComparer.Ordinal).Count() != Devices.Count)
        {
            throw new InvalidOperationException($"Hay tokens repetidos en '{PocDeviceDefaults.DevicesSection}'.");
        }
    }
}

/// <summary>Identidad ficticia de un dispositivo de la PoC.</summary>
internal sealed class PocDeviceOptions
{
    public string Token { get; set; } = string.Empty;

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

        var device = FindDevice(token);
        if (device is null)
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

    // Comparación en tiempo constante: los tokens de campo viajan por el túnel.
    private PocDeviceOptions? FindDevice(string token)
    {
        var candidate = Encoding.UTF8.GetBytes(token);
        PocDeviceOptions? match = null;
        foreach (var device in Options.Devices)
        {
            if (CryptographicOperations.FixedTimeEquals(candidate, Encoding.UTF8.GetBytes(device.Token)))
            {
                match = device;
            }
        }

        return match;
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
