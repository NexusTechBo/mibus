using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using static MiBus.IntegrationTests.Tracking.PocData;

namespace MiBus.IntegrationTests.Tracking;

/// <summary>Correcciones de la revisión del Hito 1: errores del hub, campos obligatorios, /poc local, límites, tokens.</summary>
public sealed class TrackingHardeningTests
{
    // SignalR antepone este texto fijo a todo error de un método; un HubException agrega " HubException: <mensaje>".
    private const string GenericHubError = "An unexpected error occurred invoking 'SendPositions' on the server.";
    private const string InvalidBatchMarker = "HubException: invalid-batch: ";

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    // ---------- 1) Errores del hub

    [Fact]
    public async Task Hub_InvalidBatch_MessageStartsWithInvalidBatchPrefix()
    {
        await using var api = new TrackingApiFactory();
        await using var driver = api.CreateHubConnection(accessToken: Bus1Token);
        await driver.StartAsync(_ct);

        var error = await Assert.ThrowsAsync<HubException>(() =>
            driver.InvokeAsync<PositionBatchResult>("SendPositions", Batch(), _ct));

        Assert.Equal(
            GenericHubError + " HubException: invalid-batch: El lote de posiciones no es válido. " +
            "El lote debe tener entre 1 y 500 posiciones.",
            error.Message);
    }

    [Fact]
    public async Task Hub_InvalidDirection_MessageStartsWithInvalidBatchPrefix()
    {
        await using var api = new TrackingApiFactory();
        await using var receiver = await api.StartReceiverAsync(_ct);

        var error = await Assert.ThrowsAsync<HubException>(() =>
            receiver.Connection.InvokeAsync<object>("JoinLine", Line105, 7, _ct));

        Assert.Equal(
            "An unexpected error occurred invoking 'JoinLine' on the server. " +
            "HubException: invalid-batch: El sentido no es válido. Use \"Outbound\" o \"Inbound\".",
            error.Message);
    }

    [Fact]
    public async Task IncompleteDriverIdentity_IsServerError_NotInvalidBatch()
    {
        await using var api = new TrackingApiFactory(configureTestServices: UseIncompleteDriverIdentity);
        using var client = api.CreateClient();
        await using var driver = api.CreateHubConnection();
        await driver.StartAsync(_ct);
        var batch = Batch(Position(1, DateTimeOffset.UtcNow.AddSeconds(-1)));

        var hubError = await Assert.ThrowsAsync<HubException>(() =>
            driver.InvokeAsync<PositionBatchResult>("SendPositions", batch, _ct));
        using var response = await PostPositionsAsync(client, "cualquiera", batch, _ct);

        Assert.Equal(GenericHubError, hubError.Message);
        Assert.DoesNotContain("invalid-batch", hubError.Message, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    // ---------- 2) Campos obligatorios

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
    public async Task Http_PositionMissingRequiredField_Returns400AndIsNotBroadcast(string name, string positionJson)
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);

        using var response = await PostJsonAsync(
            client, Bus1Token, $$"""{ "sessionId": "{{Guid.NewGuid()}}", "positions": [ {{positionJson}} ] }""");

        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{name}: {response.StatusCode}");
        await AssertOnlySentinelIsBroadcastAsync(client, receiver);
    }

    [Fact]
    public async Task Hub_PositionWithLatitudeInsteadOfLat_FailsWithInvalidBatchAndIsNotBroadcast()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        await using var receiver = await api.StartReceiverAsync(_ct);
        await receiver.JoinLineAsync(Line105, Direction.Outbound, _ct);
        await using var driver = api.CreateHubConnection(accessToken: Bus1Token);
        await driver.StartAsync(_ct);
        var wrongField = new
        {
            sessionId = Guid.NewGuid(),
            positions = new[] { new { seq = 1, latitude = -17.39, lng = -66.15, accuracyM = 5.0, recordedAt = DateTimeOffset.UtcNow } },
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
        await AssertOnlySentinelIsBroadcastAsync(client, receiver);
    }

    [Fact]
    public async Task Hub_PositionWithoutOptionalFields_IsAccepted()
    {
        await using var api = new TrackingApiFactory();
        await using var driver = api.CreateHubConnection(accessToken: Bus1Token);
        await driver.StartAsync(_ct);
        var batch = new
        {
            sessionId = Guid.NewGuid(),
            positions = new[] { new { seq = 3L, lat = -17.39, lng = -66.15, accuracyM = 5.0, recordedAt = DateTimeOffset.UtcNow.AddSeconds(-1) } },
        };

        var result = await driver.InvokeAsync<PositionBatchResult>("SendPositions", batch, _ct);

        Assert.Equal(new(1, 0, 0, 3), result);
    }

    // ---------- 3) /poc/* solo local y directo

    [Theory]
    [InlineData("Cf-Connecting-Ip", "190.129.1.10")]
    [InlineData("X-Forwarded-For", "190.129.1.10")]
    [InlineData("Forwarded", "for=190.129.1.10")]
    public async Task Poc_WithProxyHeaders_Returns404(string header, string value)
    {
        await using var api = new TrackingApiFactory();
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
        await using var api = new TrackingApiFactory(remoteIpAddress: IPAddress.Parse("192.168.1.50"));
        using var client = api.CreateClient();

        using var stats = await client.GetAsync("/poc/stats", _ct);
        using var csv = await client.GetAsync("/poc/positions.csv", _ct);

        Assert.Equal(HttpStatusCode.NotFound, stats.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, csv.StatusCode);
    }

    [Fact]
    public async Task Poc_FromIpv6Loopback_Returns200()
    {
        await using var api = new TrackingApiFactory(remoteIpAddress: IPAddress.IPv6Loopback);
        using var client = api.CreateClient();

        using var stats = await client.GetAsync("/poc/stats", _ct);

        Assert.Equal(HttpStatusCode.OK, stats.StatusCode);
    }

    // ---------- 4) Tokens reemplazables por user-secrets

    [Fact]
    public async Task PocDevices_TokenOverriddenByIndex_ReplacesDefaultToken()
    {
        const string LongToken = "Vw3kq9Zt0mPpLx7sYb2RcN4eHfJu6AaD";
        await using var api = new TrackingApiFactory(settings: new Dictionary<string, string>
        {
            ["Poc:Devices:0:Token"] = LongToken,
        });
        using var client = api.CreateClient();
        var batch = Batch(Position(1, DateTimeOffset.UtcNow.AddSeconds(-1)));

        using var oldToken = await PostPositionsAsync(client, Bus1Token, batch, _ct);
        var withNewToken = await SendAsync(client, LongToken, batch, _ct);

        Assert.Equal(HttpStatusCode.Unauthorized, oldToken.StatusCode);
        Assert.Equal(new(1, 0, 0, 1), withNewToken);
    }

    [Fact]
    public async Task PocDevices_ShortTokens_LogWarningAtStartup()
    {
        var logs = new ListLoggerProvider();
        await using var api = new TrackingApiFactory(configureTestServices: services =>
            services.AddSingleton<ILoggerProvider>(logs));

        using var client = api.CreateClient();

        var warnings = logs.Messages.Where(m => m.Contains("no usar con el túnel", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, warnings.Count);
        Assert.Contains(warnings, w => w.Contains(Bus1.ToString(), StringComparison.Ordinal));
        Assert.DoesNotContain(warnings, w => w.Contains(Bus1Token, StringComparison.Ordinal));
    }

    // ---------- 5) Límite de cuerpo

    /// <summary>El TestServer no aplica límites de cuerpo: esta prueba usa Kestrel real en un puerto libre.</summary>
    [Fact]
    public async Task Http_BodyLargerThan256KB_Returns413()
    {
        await using var api = new TrackingApiFactory();
        api.UseKestrel(0);
        api.StartServer();
        using var client = api.CreateClient();
        var padding = new string('x', 300 * 1024);
        var json = $$"""{ "sessionId": "{{Guid.NewGuid()}}", "padding": "{{padding}}", "positions": [] }""";

        using var response = await PostJsonAsync(client, Bus1Token, json);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    // ---------- Ayudas

    private async Task AssertOnlySentinelIsBroadcastAsync(HttpClient client, BusMovedReceiver receiver)
    {
        await SendAsync(client, Bus1Token, Batch(Position(99, DateTimeOffset.UtcNow.AddSeconds(-1), lat: -17.25)), _ct);

        var first = await receiver.NextAsync();
        Assert.Equal(-17.25, first.Lat);
        Assert.False(receiver.HasPending);
    }

    private async Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string token, string json)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/driver/positions")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new("Bearer", token);
        return await client.SendAsync(request, _ct);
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

    /// <summary>Autentica siempre como chofer pero sin los claims de bus/línea (identidad incompleta).</summary>
    private sealed class IncompleteDriverHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "IncompleteDriver";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, "Driver")], SchemeName);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
    }

    /// <summary>Proveedor de logs en memoria.</summary>
    private sealed class ListLoggerProvider : ILoggerProvider
    {
        private readonly List<string> _messages = [];

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_messages)
                {
                    return [.. _messages];
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new ListLogger(this);

        public void Dispose()
        {
        }

        private sealed class ListLogger(ListLoggerProvider provider) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                lock (provider._messages)
                {
                    provider._messages.Add(formatter(state, exception));
                }
            }
        }
    }
}
