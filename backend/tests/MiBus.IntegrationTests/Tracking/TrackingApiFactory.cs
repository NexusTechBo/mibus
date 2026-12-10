using System.Net;
using MiBus.IntegrationTests.Database;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.IntegrationTests.Tracking;

internal sealed class TrackingApiFactory(
    string environment = "Development",
    IReadOnlyDictionary<string, string>? settings = null) : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:Redis", RedisFixture.Current.ConnectionString);
        builder.UseSetting("Redis:KeyPrefix", RedisFixture.NewKeyPrefix());
        builder.UseSetting("Tracking:LineBroadcastMinInterval", "00:00:00");
        builder.UseSetting("Tracking:Live:LineReadCacheTtl", "00:00:00");
        if (environment != "Development")
        {
            builder.UseSetting("Auth:Jwt:SigningKey", TestKeys.JwtSigningKey);
            builder.UseSetting("Auth:TotpEncryptionKey", TestKeys.TotpEncryptionKey);
            builder.UseSetting("Auth:AllowedOrigins:0", "https://panel.test.bo");
        }

        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
            services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(IPAddress.Loopback)));
    }
}

internal sealed class RemoteIpStartupFilter(IPAddress remoteIpAddress) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((context, nextMiddleware) =>
        {
            context.Connection.RemoteIpAddress = remoteIpAddress;
            return nextMiddleware(context);
        });
        next(app);
    };
}

internal static class TestKeys
{
    public const string JwtSigningKey = "dGVzdC1zaWduaW5nLWtleS1mb3ItbWlidXMtdGVzdHM=";
    public const string TotpEncryptionKey = "dGVzdC10b3RwLWtleS1mb3ItbWlidXMtdGVzdHMtMDA=";
}
