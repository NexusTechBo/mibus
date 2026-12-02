using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Auth;

internal static class AuthRateLimiting
{
    public const string Policy = "auth";
    public const string RefreshPolicy = "auth-refresh";
    public const string ProblemType = "too-many-requests";

    public static IServiceCollection AddAuthRateLimiting(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = WriteRejectionAsync;
            options.AddPolicy(Policy, context => PerIp(context, security => security.LoginPermitsPerMinute));
            options.AddPolicy(RefreshPolicy, context => PerIp(context, security => security.RefreshPermitsPerMinute));
        });

    private static RateLimitPartition<string> PerIp(HttpContext context, Func<AuthSecurityOptions, int> permitsPerMinute)
    {
        var security = context.RequestServices.GetRequiredService<IOptionsMonitor<AuthSecurityOptions>>().CurrentValue;
        var permits = Math.Max(1, permitsPerMinute(security));
        var partition = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetTokenBucketLimiter(partition, _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = permits,
            TokensPerPeriod = permits,
            ReplenishmentPeriod = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        });
    }

    private static async ValueTask WriteRejectionAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        await context.HttpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Type = ProblemType,
                Title = "Demasiados intentos",
                Detail = "Hizo demasiados intentos seguidos. Espere un momento y vuelva a intentar.",
            },
            options: null,
            contentType: "application/problem+json",
            cancellationToken: cancellationToken);
    }
}
