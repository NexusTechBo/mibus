using System.Net;
using System.Security.Cryptography;
using System.Text;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.Infrastructure.Identity;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Tracking;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MiBus.IntegrationTests.Identity;

public sealed class AuthHardeningTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task ChallengeToken_UsedAsBearer_IsUnauthorized()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var start = await client.StartLoginAsync(user, _ct);

        using var response = await client.GetWithAsync("/auth/me", _ct, bearer: start.ChallengeToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task UnsignedJwt_IsUnauthorized()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var header = Base64UrlEncoder.Encode("""{"alg":"none","typ":"JWT"}""");
        var payload = Base64UrlEncoder.Encode(PanelPayload(user, api));

        using var response = await client.GetWithAsync("/auth/me", _ct, bearer: $"{header}.{payload}.");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task JwtSignedWithAnotherKey_IsUnauthorized()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var forged = new JsonWebTokenHandler().CreateToken(
            PanelPayload(user, api),
            new SigningCredentials(new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)), SecurityAlgorithms.HmacSha256));

        using var response = await client.GetWithAsync("/auth/me", _ct, bearer: forged);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("https://evil.example", false, HttpStatusCode.Forbidden)]
    [InlineData(null, false, HttpStatusCode.Forbidden)]
    [InlineData(IdentityApiFactory.PanelOrigin, false, HttpStatusCode.OK)]
    [InlineData("https://evil.example", true, HttpStatusCode.OK)]
    public async Task HubNegotiate_WithCookie_RequiresAnAllowedOrigin(string? origin, bool withBearer, HttpStatusCode expected)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);

        using var response = await client.PostJsonAsync(
            "/hubs/tracking/negotiate?negotiateVersion=1",
            null,
            _ct,
            withBearer ? null : cookies,
            origin,
            bearer: withBearer ? cookies["__Host-mibus_at"] : null);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task UnreadableTotpSecret_ReturnsAControlledError()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var otherKey = new AesGcmTotpSecretProtector(Options.Create(new TotpEncryptionOptions
        {
            TotpEncryptionKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
        }));
        await using (var command = database.Admin.CreateCommand("UPDATE users SET totp_secret_enc = @secret WHERE id = @id"))
        {
            command.Parameters.AddWithValue("secret", otherKey.Protect(user.TotpSecret, user.Id));
            command.Parameters.AddWithValue("id", user.Id);
            await command.ExecuteNonQueryAsync(_ct);
        }

        var start = await client.StartLoginAsync(user, _ct);
        using var response = await client.PostJsonAsync(
            "/auth/login/mfa", new { challengeToken = start.ChallengeToken, code = IdentitySeed.Totp(user.TotpSecret, api.Clock.Now) }, _ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("mfa-unavailable", await response.ProblemTypeAsync(_ct));
    }

    [Fact]
    public async Task RefreshHasItsOwnRateLimitBucket()
    {
        await using var api = new IdentityApiFactory(database, loginPermitsPerMinute: 2);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct);
        using var login = await client.PostJsonAsync(
            "/driver/auth/login", new { ci = driver.Ci, pin = driver.Pin, deviceId = "phone-q" }, _ct, origin: null);
        var session = await login.ReadAsync<DriverSessionResponse>(_ct);
        using var exhausting = await client.PostJsonAsync(
            "/driver/auth/login", new { ci = driver.Ci, pin = "000000", deviceId = "phone-q" }, _ct, origin: null);
        using var limited = await client.PostJsonAsync(
            "/driver/auth/login", new { ci = driver.Ci, pin = driver.Pin, deviceId = "phone-q" }, _ct, origin: null);

        using var refresh = await client.PostJsonAsync(
            "/driver/auth/refresh", new { refreshToken = session.RefreshToken, deviceId = "phone-q" }, _ct, origin: null);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
    }

    [Theory]
    [InlineData("Auth:AllowedOrigins:0", "", "Auth:AllowedOrigins")]
    [InlineData("Auth:Jwt:SigningKey", "dEijkZ9+XCZMMGclp14/ashaLRymU2CrAY/nmGtM874=", "Auth:Jwt:SigningKey")]
    [InlineData("Auth:TotpEncryptionKey", "67WbYbb9rp9sqI3dId+/aFZdQGrAG+NCAUJaLq5TtFc=", "Auth:TotpEncryptionKey")]
    public async Task Production_WithUnsafeAuthConfiguration_FailsToStart(string key, string value, string expectedInMessage)
    {
        await using var api = new TrackingApiFactory("Production", new Dictionary<string, string> { [key] = value });

        var error = Record.Exception(() => api.CreateClient());

        Assert.NotNull(error);
        Assert.Contains(expectedInMessage, Flatten(error), StringComparison.Ordinal);
    }

    private static string PanelPayload(SeededUser user, IdentityApiFactory api)
    {
        var now = api.Clock.Now.ToUnixTimeSeconds();
        return $$"""
            {"iss":"mibus-api","aud":"mibus-panel","sub":"{{user.Id}}","tenant_id":"{{user.TenantId}}","role":"TenantAdmin",
             "jti":"{{Guid.NewGuid():N}}","iat":{{now}},"nbf":{{now}},"exp":{{now + 600}}}
            """;
    }

    private static string Flatten(Exception exception)
    {
        var text = new StringBuilder();
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            text.AppendLine(current.Message);
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    text.AppendLine(Flatten(inner));
                }
            }
        }

        return text.ToString();
    }
}
