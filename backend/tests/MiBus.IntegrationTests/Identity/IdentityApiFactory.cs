using System.Net;
using System.Net.Http.Json;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Tracking;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.IntegrationTests.Identity;

internal sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    private DateTimeOffset _now = now;

    public DateTimeOffset Now => _now;

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan delta) => _now += delta;
}

internal sealed class IdentityApiFactory(
    PostgresFixture database,
    string environment = "Development",
    int loginPermitsPerMinute = 10_000,
    IReadOnlyDictionary<string, string>? settings = null,
    Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<Program>
{
    public const string PanelOrigin = "http://localhost:4200";

    public ManualTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);

    public PostgresFixture Database => database;

    public string KeyPrefix { get; } = RedisFixture.NewKeyPrefix();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:App", database.AppConnectionString);
        builder.UseSetting("ConnectionStrings:Platform", database.PlatformConnectionString);
        builder.UseSetting("ConnectionStrings:Public", database.PublicConnectionString);
        builder.UseSetting("Auth:Jwt:SigningKey", TestKeys.JwtSigningKey);
        builder.UseSetting("Auth:TotpEncryptionKey", TestKeys.TotpEncryptionKey);
        builder.UseSetting("Auth:AllowedOrigins:0", PanelOrigin);
        builder.UseSetting("Auth:LoginPermitsPerMinute", loginPermitsPerMinute.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("ConnectionStrings:Redis", RedisFixture.Current.ConnectionString);
        builder.UseSetting("Redis:KeyPrefix", KeyPrefix);
        builder.UseSetting("Tracking:LineBroadcastMinInterval", "00:00:00");
        builder.UseSetting("Tracking:Live:LineReadCacheTtl", "00:00:00");
        foreach (var (key, value) in settings ?? new Dictionary<string, string>())
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IStartupFilter>(new LoopbackStartupFilter());
            configureServices?.Invoke(services);
        });
    }

    public HttpClient CreateApiClient() => CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private sealed class LoopbackStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Loopback;
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}

internal sealed class CookieJar
{
    private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);

    public string? this[string name] => _cookies.GetValueOrDefault(name);

    public bool IsEmpty => _cookies.Count == 0;

    public void Update(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            return;
        }

        foreach (var header in values)
        {
            var nameValue = header.Split(';', 2)[0];
            var separator = nameValue.IndexOf('=', StringComparison.Ordinal);
            var name = nameValue[..separator];
            var value = nameValue[(separator + 1)..];
            var expired = header.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase);
            if (expired || value.Length == 0)
            {
                _cookies.Remove(name);
            }
            else
            {
                _cookies[name] = value;
            }
        }
    }

    public CookieJar Clone()
    {
        var copy = new CookieJar();
        foreach (var (name, value) in _cookies)
        {
            copy._cookies[name] = value;
        }

        return copy;
    }

    public void Apply(HttpRequestMessage request)
    {
        if (_cookies.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", _cookies.Select(c => $"{c.Key}={c.Value}")));
        }
    }
}

internal static class HttpTestExtensions
{
    public static async Task<HttpResponseMessage> PostJsonAsync(
        this HttpClient client,
        string path,
        object? body,
        CancellationToken cancellationToken,
        CookieJar? cookies = null,
        string? origin = IdentityApiFactory.PanelOrigin,
        string? bearer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await SendAsync(client, request, cancellationToken, cookies, origin, bearer);
    }

    public static async Task<HttpResponseMessage> GetWithAsync(
        this HttpClient client,
        string path,
        CancellationToken cancellationToken,
        CookieJar? cookies = null,
        string? bearer = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        return await SendAsync(client, request, cancellationToken, cookies, origin: null, bearer);
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpRequestMessage request,
        CancellationToken cancellationToken,
        CookieJar? cookies,
        string? origin,
        string? bearer)
    {
        cookies?.Apply(request);
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
        }

        var response = await client.SendAsync(request, cancellationToken);
        cookies?.Update(response);
        return response;
    }
}
