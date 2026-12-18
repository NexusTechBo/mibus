using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace MiBus.Api.Http;

internal sealed class EntityTagFilter(string cacheControl) : IEndpointFilter
{
    public const string PrivateRevalidate = "private, no-cache";

    public static EntityTagFilter Public(int maxAgeSeconds) =>
        new(string.Create(CultureInfo.InvariantCulture, $"public, max-age={maxAgeSeconds}"));

    public static EntityTagFilter Private() => new(PrivateRevalidate);

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var result = await next(context);
        var inner = result is INestedHttpResult nested ? nested.Result : result;
        if (inner is not IValueHttpResult { Value: { } value }
            || inner is IStatusCodeHttpResult { StatusCode: not (null or StatusCodes.Status200OK) })
        {
            return result;
        }

        var httpContext = context.HttpContext;
        var serializer = httpContext.RequestServices.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
        var body = JsonSerializer.SerializeToUtf8Bytes(value, value.GetType(), serializer);
        var etag = new EntityTagHeaderValue($"\"{Base64Url.EncodeToString(SHA256.HashData(body))}\"", isWeak: true);

        var headers = httpContext.Response.Headers;
        headers.ETag = etag.ToString();
        headers.CacheControl = cacheControl;
        return Matches(httpContext.Request, etag)
            ? TypedResults.StatusCode(StatusCodes.Status304NotModified)
            : new JsonBodyResult(body);
    }

    private static bool Matches(HttpRequest request, EntityTagHeaderValue etag) =>
        request.GetTypedHeaders().IfNoneMatch is { Count: > 0 } candidates
        && candidates.Any(candidate => candidate.Equals(EntityTagHeaderValue.Any) || candidate.Compare(etag, useStrongComparison: false));

    private sealed class JsonBodyResult(byte[] body) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            httpContext.Response.StatusCode = StatusCodes.Status200OK;
            httpContext.Response.ContentType = "application/json; charset=utf-8";
            httpContext.Response.ContentLength = body.Length;
            return httpContext.Response.Body.WriteAsync(body, httpContext.RequestAborted).AsTask();
        }
    }
}
