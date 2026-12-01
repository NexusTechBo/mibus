using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Auth;

/// <summary>
/// Esquema por defecto fuera de Development mientras no exista JWT (Hito 2): nunca autentica y responde
/// 401 al desafío, así los endpoints protegidos fallan cerrados en vez de lanzar por falta de esquema.
/// </summary>
internal sealed class NoAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>Nombre del esquema.</summary>
    public const string SchemeName = "None";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
        Task.FromResult(AuthenticateResult.NoResult());
}
