using System.Net;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.Application.Tracking.Contracts;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Tracking;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace MiBus.IntegrationTests.Identity;

public sealed class AuthSecurityTests(PostgresFixture database)
{
    private const string GenericHubError = "An unexpected error occurred invoking 'SendPositions' on the server.";

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task DriverToken_AgainstPanelMe_IsForbidden()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var session = await SignInDriverAsync(api, client);

        using var response = await client.GetWithAsync("/auth/me", _ct, bearer: session.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PanelMe_WithoutCredentials_IsUnauthorized()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var response = await client.GetWithAsync("/auth/me", _ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task PanelAccessToken_ExpiresAfterFifteenMinutes()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);

        api.Clock.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(31));
        using var response = await client.GetWithAsync("/auth/me", _ct, cookies);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData(null)]
    public async Task CookieAuthenticatedPost_FromForeignOrMissingOrigin_IsForbidden(string? origin)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);

        using var refresh = await client.PostJsonAsync("/auth/refresh", null, _ct, cookies.Clone(), origin: origin);
        using var change = await client.PostJsonAsync(
            "/auth/password/change", new { currentPassword = user.Password, newPassword = "clave-nueva-segura" }, _ct, cookies.Clone(), origin: origin);
        using var allowed = await client.PostJsonAsync("/auth/refresh", null, _ct, cookies);

        Assert.Equal(HttpStatusCode.Forbidden, refresh.StatusCode);
        Assert.Equal("origin-not-allowed", await refresh.ProblemTypeAsync(_ct));
        Assert.Equal(HttpStatusCode.Forbidden, change.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, allowed.StatusCode);
    }

    [Fact]
    public async Task PanelLogin_FromForeignOrigin_IsForbidden()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var response = await client.PostJsonAsync(
            "/auth/login", new { email = "a@test.bo", password = "clave-de-prueba" }, _ct, origin: "https://evil.example");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Hub_InDevelopment_DriverJwtIsAuthorizedButSendPositionsStillNeedsPocClaims()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var session = await SignInDriverAsync(api, client);

        var viaQuery = await InvokeSendPositionsAsync(api, query: "?access_token=" + session.AccessToken);
        var viaHeader = await InvokeSendPositionsAsync(api, accessToken: session.AccessToken);
        var withPocToken = await api.SendPocBatchAsync(_ct);

        Assert.Equal(GenericHubError, viaQuery.Message);
        Assert.Equal(GenericHubError, viaHeader.Message);
        Assert.Equal(new(1, 0, 0, 1), withPocToken);
    }

    [Fact]
    public async Task Hub_InDevelopment_PanelTokenCannotSendPositions()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var user = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct);
        var cookies = await client.SignInAsync(api, user, _ct);

        var error = await InvokeSendPositionsAsync(api, accessToken: cookies["__Host-mibus_at"]);

        Assert.Contains("unauthorized", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Hub_OutsideDevelopment_AcceptsOnlyJwt()
    {
        await using var api = new IdentityApiFactory(database, environment: "Production");
        using var client = api.CreateApiClient();
        var session = await SignInDriverAsync(api, client);

        var withJwt = await InvokeSendPositionsAsync(api, accessToken: session.AccessToken);
        var withPocToken = await InvokeSendPositionsAsync(api, accessToken: PocData.Bus1Token);

        Assert.Equal(GenericHubError, withJwt.Message);
        Assert.Contains("unauthorized", withPocToken.Message, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<DriverSessionResponse> SignInDriverAsync(IdentityApiFactory api, HttpClient client)
    {
        var tenant = await database.CreateTenantAsync(_ct);
        var driver = await database.CreateDriverAsync(tenant.Id, _ct);
        using var response = await client.PostJsonAsync(
            "/driver/auth/login", new { ci = driver.Ci, pin = driver.Pin, deviceId = "phone-" + TestData.Unique() }, _ct, origin: null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<DriverSessionResponse>(_ct);
    }

    private async Task<HubException> InvokeSendPositionsAsync(IdentityApiFactory api, string? accessToken = null, string query = "")
    {
        await using var connection = api.CreateHubConnection(accessToken, query);
        await connection.StartAsync(_ct);
        return await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync<PositionBatchResult>(
            "SendPositions", PocData.Batch(PocData.Position(1, DateTimeOffset.UtcNow.AddSeconds(-1))), _ct));
    }
}

internal static class IdentityHubExtensions
{
    public static HubConnection CreateHubConnection(this IdentityApiFactory api, string? accessToken = null, string query = "")
    {
        var server = api.Server;
        return new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "/hubs/tracking" + query), options =>
            {
                options.HttpMessageHandlerFactory = _ => server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                if (accessToken is not null)
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
                }
            })
            .Build();
    }

    public static async Task<PositionBatchResult> SendPocBatchAsync(this IdentityApiFactory api, CancellationToken cancellationToken)
    {
        await using var connection = api.CreateHubConnection(PocData.Bus1Token);
        await connection.StartAsync(cancellationToken);
        return await connection.InvokeAsync<PositionBatchResult>(
            "SendPositions", PocData.Batch(PocData.Position(1, DateTimeOffset.UtcNow.AddSeconds(-1))), cancellationToken);
    }
}
