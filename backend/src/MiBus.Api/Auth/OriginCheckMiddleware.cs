using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Auth;

internal sealed class OriginCheckMiddleware(RequestDelegate next, IOptionsMonitor<AuthSecurityOptions> options)
{
    public const string ProblemType = "origin-not-allowed";

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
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

        if (origin.Length > 0 && options.CurrentValue.AllowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase))
        {
            await next(context);
            return;
        }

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
