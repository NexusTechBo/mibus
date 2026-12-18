using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Options;

namespace MiBus.Api.Public;

internal sealed class PublicAccessOptions
{
    public const string Section = "Public";

    public int PermitsPerMinute { get; set; } = 300;
}

internal static class PublicAccess
{
    public const string PathPrefix = "/public";
    public const string RateLimitPolicy = "public";

    public static IServiceCollection AddPublicAccess(this IServiceCollection services)
    {
        services.AddOptions<PublicAccessOptions>()
            .BindConfiguration(PublicAccessOptions.Section)
            .Validate(options => options.PermitsPerMinute > 0, "Public:PermitsPerMinute debe ser mayor a cero.")
            .ValidateOnStart();
        services.Configure<RateLimiterOptions>(options => options.AddPolicy(RateLimitPolicy, PerIp));
        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
        });
        services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
        services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
        return services;
    }

    public static IApplicationBuilder UsePublicCompression(this IApplicationBuilder app) =>
        app.UseWhen(
            context => context.Request.Path.StartsWithSegments(PathPrefix, StringComparison.OrdinalIgnoreCase),
            branch => branch.UseResponseCompression());

    public static string PartitionKey(IPAddress? address)
    {
        if (address is null)
        {
            return "unknown";
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }

        var bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    private static RateLimitPartition<string> PerIp(HttpContext context)
    {
        var permits = context.RequestServices.GetRequiredService<IOptionsMonitor<PublicAccessOptions>>().CurrentValue.PermitsPerMinute;
        return RateLimitPartition.GetTokenBucketLimiter(PartitionKey(context.Connection.RemoteIpAddress), _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = permits,
            TokensPerPeriod = permits,
            ReplenishmentPeriod = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        });
    }
}
