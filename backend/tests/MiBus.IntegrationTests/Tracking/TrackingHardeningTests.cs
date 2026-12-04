using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static MiBus.IntegrationTests.Tracking.TrackingScenario;

namespace MiBus.IntegrationTests.Tracking;

public sealed class TrackingHardeningTests(PostgresFixture database)
{
    private const string GenericHubError = "An unexpected error occurred invoking 'SendPositions' on the server.";
    private const string InvalidBatchMarker = "HubException: invalid-batch: ";

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Hub_InvalidBatch_MessageStartsWithInvalidBatchPrefix()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var driver = api.CreateHubConnection(accessToken: driving.Token);
        await driver.StartAsync(_ct);

        var error = await Assert.ThrowsAsync<HubException>(() =>
            driver.InvokeAsync<PositionBatchResult>("SendPositions", Batch(), _ct));

        Assert.Equal(
            GenericHubError + " HubException: invalid-batch: El lote de posiciones no es válido. " +
            "El lote debe tener entre 1 y 500 posiciones.",
            error.Message);
    }

    [Fact]
    public async Task Hub_NoActiveShift_MessageHasTheNoActiveShiftPrefix()
    {
        await using var api = new IdentityApiFactory(database);
        var fleet = await database.CreateFleetAsync(_ct);
        var driver = await database.AddDriverAsync(fleet.TenantId, _ct);

        var error = await Assert.ThrowsAsync<HubException>(() =>
            api.SendAsync(api.TokenFor(driver), Batch(Position(1, api.Clock.Now)), _ct));

        Assert.Equal(
            GenericHubError + " HubException: no-active-shift: No tiene un turno activo. Inicie un turno para compartir su ubicación; " +
            "las posiciones de este lote se descartan.",
            error.Message);
    }

    [Fact]
    public async Task Hub_InvalidDirection_MessageStartsWithInvalidBatchPrefix()
    {
        await using var api = new IdentityApiFactory(database);
        await using var receiver = await api.StartReceiverAsync(_ct);

        var error = await Assert.ThrowsAsync<HubException>(() =>
            receiver.Connection.InvokeAsync<object>("JoinLine", Guid.NewGuid(), 7, _ct));

        Assert.Equal(
            "An unexpected error occurred invoking 'JoinLine' on the server. " +
            "HubException: invalid-batch: El sentido no es válido. Use \"Outbound\" o \"Inbound\".",
            error.Message);
    }

    [Fact]
    public async Task IncompleteDriverIdentity_IsUnauthorized_NotInvalidBatch()
    {
        await using var api = new IdentityApiFactory(database, configureServices: UseIncompleteDriverIdentity);
        await using var driver = api.CreateHubConnection();
        await driver.StartAsync(_ct);
        var batch = Batch(Position(1, DateTimeOffset.UtcNow.AddSeconds(-1)));

        var hubError = await Assert.ThrowsAsync<HubException>(() =>
            driver.InvokeAsync<PositionBatchResult>("SendPositions", batch, _ct));

        Assert.Contains("unauthorized", hubError.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("invalid-batch", hubError.Message, StringComparison.Ordinal);
    }

    public static TheoryData<string, string> PositionsMissingRequiredFields()
    {
        var recordedAt = DateTimeOffset.UtcNow.AddSeconds(-2).ToString("O");
        return new()
        {
            { "emptyObject", "{}" },
            { "latitudeInsteadOfLat", $$"""{ "seq": 1, "latitude": -17.39, "lng": -66.15, "accuracyM": 5, "recordedAt": "{{recordedAt}}" }""" },
            { "noRecordedAt", """{ "seq": 1, "lat": -17.39, "lng": -66.15, "accuracyM": 5 }""" },
            { "noSeq", $$"""{ "lat": -17.39, "lng": -66.15, "accuracyM": 5, "recordedAt": "{{recordedAt}}" }""" },
        };
    }

    [Theory]
    [MemberData(nameof(PositionsMissingRequiredFields))]
    public async Task Hub_PositionMissingRequiredField_FailsWithInvalidBatchAndIsNotBroadcast(string name, string positionJson)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        using var batch = JsonDocument.Parse($$"""{ "sessionId": "{{Guid.NewGuid()}}", "positions": [ {{positionJson}} ] }""");

        var error = await Assert.ThrowsAsync<HubException>(() => api.SendAsync(driving.Token, batch.RootElement, _ct));

        Assert.True(error.Message.Contains(InvalidBatchMarker, StringComparison.Ordinal), $"{name}: {error.Message}");
        await AssertOnlySentinelIsBroadcastAsync(api, driving, receiver);
    }

    [Fact]
    public async Task Hub_PositionWithLatitudeInsteadOfLat_FailsWithInvalidBatchAndIsNotBroadcast()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(driving.Fleet.LineId, Direction.Outbound, _ct);
        await using var driver = api.CreateHubConnection(accessToken: driving.Token);
        await driver.StartAsync(_ct);
        var wrongField = new
        {
            sessionId = Guid.NewGuid(),
            positions = new[] { new { seq = 1, latitude = -17.39, lng = -66.15, accuracyM = 5.0, recordedAt = api.Clock.Now } },
        };
        var emptyPosition = new { sessionId = Guid.NewGuid(), positions = new[] { new { } } };

        var wrongFieldError = await Assert.ThrowsAsync<HubException>(() =>
            driver.InvokeAsync<PositionBatchResult>("SendPositions", wrongField, _ct));
        var emptyError = await Assert.ThrowsAsync<HubException>(() =>
            driver.InvokeAsync<PositionBatchResult>("SendPositions", emptyPosition, _ct));

        Assert.Equal(
            GenericHubError + " HubException: invalid-batch: El lote no tiene el formato esperado en '$.positions[0]': " +
            "faltan campos obligatorios o algún valor tiene un tipo inválido.",
            wrongFieldError.Message);
        Assert.Contains(InvalidBatchMarker, emptyError.Message, StringComparison.Ordinal);
        await AssertOnlySentinelIsBroadcastAsync(api, driving, receiver);
    }

    [Fact]
    public async Task Hub_PositionWithoutOptionalFields_IsAccepted()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var driving = await api.StartDrivingAsync(client, _ct);
        var batch = new
        {
            sessionId = Guid.NewGuid(),
            positions = new[] { new { seq = 3L, lat = -17.39, lng = -66.15, accuracyM = 5.0, recordedAt = api.Clock.Now.AddSeconds(-1) } },
        };

        var result = await api.SendAsync(driving.Token, batch, _ct);

        Assert.Equal(new(1, 0, 0, 3), result);
    }

    [Fact]
    public async Task Authentication_OnlyHasTheJwtBearerScheme_AndOpaqueTokensAreRejected()
    {
        await using var api = new IdentityApiFactory(database);
        var schemes = await api.Services.GetRequiredService<IAuthenticationSchemeProvider>().GetAllSchemesAsync();
        using var client = api.CreateApiClient();

        using var response = await client.GetWithAsync("/driver/me/assignment", _ct, bearer: "poc-bus-1");

        Assert.Equal(["Bearer"], schemes.Select(scheme => scheme.Name));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("Cf-Connecting-Ip", "190.129.1.10")]
    [InlineData("X-Forwarded-For", "190.129.1.10")]
    [InlineData("Forwarded", "for=190.129.1.10")]
    public async Task Poc_WithProxyHeaders_Returns404(string header, string value)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateClient();

        foreach (var path in new[] { "/poc/stats", "/poc/positions.csv" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.TryAddWithoutValidation(header, value);
            using var response = await client.SendAsync(request, _ct);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }

        using var direct = await client.GetAsync("/poc/stats", _ct);
        Assert.Equal(HttpStatusCode.OK, direct.StatusCode);
    }

    [Fact]
    public async Task Poc_FromNonLoopbackAddress_Returns404()
    {
        await using var api = new IdentityApiFactory(database, configureServices: services =>
            services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(IPAddress.Parse("192.168.1.50"))));
        using var client = api.CreateClient();

        using var stats = await client.GetAsync("/poc/stats", _ct);
        using var csv = await client.GetAsync("/poc/positions.csv", _ct);

        Assert.Equal(HttpStatusCode.NotFound, stats.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, csv.StatusCode);
    }

    [Fact]
    public async Task Poc_FromIpv6Loopback_Returns200()
    {
        await using var api = new IdentityApiFactory(database, configureServices: services =>
            services.AddSingleton<IStartupFilter>(new RemoteIpStartupFilter(IPAddress.IPv6Loopback)));
        using var client = api.CreateClient();

        using var stats = await client.GetAsync("/poc/stats", _ct);

        Assert.Equal(HttpStatusCode.OK, stats.StatusCode);
    }

    private async Task AssertOnlySentinelIsBroadcastAsync(IdentityApiFactory api, OnShift driving, BusMovedReceiver receiver)
    {
        await api.SendAsync(driving.Token, Batch(Position(99, api.Clock.Now.AddSeconds(-1), lat: -17.25)), _ct);

        var first = await receiver.NextAsync();
        Assert.Equal(-17.25, first.Lat);
        Assert.False(receiver.HasPending);
    }

    private static void UseIncompleteDriverIdentity(IServiceCollection services)
    {
        services.AddAuthentication()
            .AddScheme<AuthenticationSchemeOptions, IncompleteDriverHandler>(IncompleteDriverHandler.SchemeName, null);
        services.PostConfigure<AuthenticationOptions>(options =>
        {
            options.DefaultScheme = IncompleteDriverHandler.SchemeName;
            options.DefaultAuthenticateScheme = IncompleteDriverHandler.SchemeName;
            options.DefaultChallengeScheme = IncompleteDriverHandler.SchemeName;
        });
    }

    private sealed class IncompleteDriverHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "IncompleteDriver";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, "Driver"), new Claim("aud", "mibus-driver")], SchemeName);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
    }
}
