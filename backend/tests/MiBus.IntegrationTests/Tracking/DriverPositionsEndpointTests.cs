using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MiBus.Application.Tracking.Contracts;
using static MiBus.IntegrationTests.Tracking.PocData;

namespace MiBus.IntegrationTests.Tracking;

/// <summary><c>POST /driver/positions</c> (transporte C).</summary>
public sealed class DriverPositionsEndpointTests
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null)]
    [InlineData("token-desconocido")]
    public async Task Post_WithoutValidToken_Returns401(string? token)
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();

        using var response = await PostPositionsAsync(client, token, Batch(Position(1, DateTimeOffset.UtcNow)), _ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Post_ValidBatch_Returns200WithConfirmation()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        var now = DateTimeOffset.UtcNow;
        var batch = Batch(
            Position(1, now.AddSeconds(-20)),
            Position(2, now.AddSeconds(-15)),
            Position(2, now.AddSeconds(-15)),
            Position(3, now.AddSeconds(-10)),
            Position(4, now.AddSeconds(-5), accuracyM: 80));

        using var response = await PostPositionsAsync(client, Bus1Token, batch, _ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync(_ct);
        using var document = JsonDocument.Parse(json);
        Assert.Equal(3, document.RootElement.GetProperty("accepted").GetInt32());
        Assert.Equal(1, document.RootElement.GetProperty("duplicates").GetInt32());
        Assert.Equal(1, document.RootElement.GetProperty("rejected").GetInt32());
        Assert.Equal(4, document.RootElement.GetProperty("lastSeq").GetInt64());
    }

    [Fact]
    public async Task Post_ContractJsonFromDocs_IsAccepted()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        var recordedAt = DateTimeOffset.UtcNow.AddSeconds(-3).ToString("O");
        var json = $$"""
            { "sessionId": "{{Guid.NewGuid()}}",
              "positions": [ { "seq": 1842, "lat": -17.3935, "lng": -66.1570, "accuracyM": 8.5,
                               "speedKmh": 23.4, "heading": 270, "recordedAt": "{{recordedAt}}" } ] }
            """;

        using var response = await PostRawAsync(client, Bus1Token, json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new(1, 0, 0, 1842), await response.Content.ReadFromJsonAsync<PositionBatchResult>(_ct));
    }

    [Theory]
    [InlineData("\"speedKmh\": null, \"heading\": null,")]
    [InlineData("")]
    [InlineData("\"speedKmh\": 0, \"heading\": 0,")]
    public async Task Post_SpeedAndHeadingNullOrOmitted_IsAccepted(string optionalFields)
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        var recordedAt = DateTimeOffset.UtcNow.AddSeconds(-3).ToString("O");
        var json = $$"""
            { "sessionId": "{{Guid.NewGuid()}}",
              "positions": [ { "seq": 1, "lat": -17.3935, "lng": -66.1570, "accuracyM": 8.5, {{optionalFields}}
                               "recordedAt": "{{recordedAt}}" } ] }
            """;

        using var response = await PostRawAsync(client, Bus1Token, json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new(1, 0, 0, 1), await response.Content.ReadFromJsonAsync<PositionBatchResult>(_ct));
    }

    [Fact]
    public async Task OpenApi_SpeedAndHeadingAreOptionalNullable()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();

        using var document = JsonDocument.Parse(await client.GetStringAsync("/openapi/v1.json", _ct));

        var schema = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("PositionDto");
        var required = schema.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ToList();
        Assert.DoesNotContain("speedKmh", required);
        Assert.DoesNotContain("heading", required);
        Assert.Contains("seq", required);
        foreach (var name in new[] { "speedKmh", "heading" })
        {
            var types = schema.GetProperty("properties").GetProperty(name).GetProperty("type")
                .EnumerateArray().Select(e => e.GetString()).ToList();
            Assert.Contains("null", types);
        }
    }

    public static TheoryData<string, string> InvalidBatches()
    {
        var now = DateTimeOffset.UtcNow;
        return new()
        {
            { "empty", JsonSerializer.Serialize(Batch(), JsonSerializerOptions.Web) },
            { "emptySession", JsonSerializer.Serialize(new PositionBatch(Guid.Empty, [Position(1, now)]), JsonSerializerOptions.Web) },
            { "unordered", JsonSerializer.Serialize(Batch(Position(2, now), Position(1, now)), JsonSerializerOptions.Web) },
            { "tooMany", JsonSerializer.Serialize(Batch([.. Enumerable.Range(1, 501).Select(seq => Position(seq, now))]), JsonSerializerOptions.Web) },
        };
    }

    [Theory]
    [MemberData(nameof(InvalidBatches))]
    public async Task Post_InvalidBatch_Returns400ValidationProblem(string name, string json)
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();

        using var response = await PostRawAsync(client, Bus1Token, json);

        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{name}: {response.StatusCode}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(_ct));
        Assert.Equal(400, document.RootElement.GetProperty("status").GetInt32());
        Assert.True(document.RootElement.TryGetProperty("errors", out _), name);
    }

    /// <summary>
    /// Un campo obligatorio ausente falla al deserializar (RespectRequiredConstructorParameters), antes del
    /// validador: es 400 pero sin el diccionario <c>errors</c> de FluentValidation.
    /// </summary>
    [Theory]
    [InlineData("noPositions")]
    [InlineData("noSessionId")]
    public async Task Post_MissingRequiredBatchField_Returns400(string name)
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        var json = name == "noPositions"
            ? $$"""{ "sessionId": "{{Guid.NewGuid()}}" }"""
            : $$"""{ "positions": [ { "seq": 1, "lat": -17.39, "lng": -66.15, "accuracyM": 5, "recordedAt": "{{DateTimeOffset.UtcNow:O}}" } ] }""";

        using var response = await PostRawAsync(client, Bus1Token, json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_MalformedJson_Returns400()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();

        using var response = await PostRawAsync(client, Bus1Token, "{ not json");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Post_FromBrowserOnDevPanelOrigin_CorsAllowsCredentials()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Options, "/driver/positions");
        request.Headers.Add("Origin", "http://localhost:4200");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");

        using var response = await client.SendAsync(request, _ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("http://localhost:4200", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Equal("true", Assert.Single(response.Headers.GetValues("Access-Control-Allow-Credentials")));
    }

    [Fact]
    public async Task OpenApi_DocumentsDriverPositionsButNotPocEndpoints()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();

        var json = await client.GetStringAsync("/openapi/v1.json", _ct);

        Assert.Contains("/driver/positions", json, StringComparison.Ordinal);
        Assert.Contains("PositionBatchResult", json, StringComparison.Ordinal);
        Assert.DoesNotContain("/poc/", json, StringComparison.Ordinal);
    }

    private static async Task<HttpResponseMessage> PostRawAsync(HttpClient client, string token, string json)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/driver/positions")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new("Bearer", token);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
