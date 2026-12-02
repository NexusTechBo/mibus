using System.Globalization;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc;

namespace MiBus.Api.Http;

internal sealed class RequestSizeLimitMiddleware(RequestDelegate next)
{
    public const string ProblemType = "payload-too-large";

    public async Task InvokeAsync(HttpContext context)
    {
        var limit = context.GetEndpoint()?.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize;
        if (limit is not { } maxBytes || context.Request.ContentLength is not { } length || length <= maxBytes)
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
        await context.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status413PayloadTooLarge,
                Type = ProblemType,
                Title = "Solicitud demasiado grande",
                Detail = string.Create(
                    CultureInfo.InvariantCulture,
                    $"El cuerpo de la solicitud no puede superar {maxBytes / 1024} KB."),
            },
            options: null,
            contentType: "application/problem+json",
            cancellationToken: context.RequestAborted);
    }
}
