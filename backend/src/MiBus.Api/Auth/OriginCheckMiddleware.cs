using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Auth;

internal sealed class OriginCheckMiddleware(RequestDelegate next, IOptionsMonitor<AuthSecurityOptions> options)
{
    public const string ProblemType = "origin-not-allowed";

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (IsCookieAuthenticatedHubRequest(request))
        {
            if (IsAllowed(request.Headers.Origin.ToString()))
            {
                await next(context);
                return;
            }

            await RejectAsync(context);
            return;
        }

        if (HttpMethods.IsGet(request.Method)
            || HttpMethods.IsHead(request.Method)
            || HttpMethods.IsOptions(request.Method)
            || HttpMethods.IsTrace(request.Method))
        {
            await next(context);
            return;
        }

        var origin = request.Headers.Origin.ToString();
        var usesCookies = AuthCookies.HasAny(request);
        var isPanelAuth = request.Path.StartsWithSegments(AuthCookies.RefreshTokenPath, StringComparison.OrdinalIgnoreCase);
        if (!usesCookies && (!isPanelAuth || origin.Length == 0))
        {
            await next(context);
            return;
        }

        if (IsAllowed(origin))
        {
            await next(context);
            return;
        }

        await RejectAsync(context);
    }

    private bool IsAllowed(string origin) =>
        origin.Length > 0 && options.CurrentValue.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase);

    private static bool IsCookieAuthenticatedHubRequest(HttpRequest request) =>
        AuthenticationSetup.IsHubRequest(request)
        && request.Cookies.ContainsKey(AuthCookies.AccessToken)
        && string.IsNullOrEmpty(request.Headers.Authorization)
        && string.IsNullOrEmpty(request.Query["access_token"]);

    private static async Task RejectAsync(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status403Forbidden,
                Type = ProblemType,
                Title = "Origen no permitido",
                Detail = "La solicitud no viene de un origen autorizado.",
            },
            options: null,
            contentType: "application/problem+json",
            cancellationToken: context.RequestAborted);
    }
}
