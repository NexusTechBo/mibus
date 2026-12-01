using System.Net;
using System.Text.Json;
using MiBus.IntegrationTests.Tracking;

namespace MiBus.IntegrationTests.Api;

public sealed class OpenApiDocumentTests
{
    [Fact]
    public async Task OpenApi_InDevelopment_IsGeneratedWithoutPocOrDriverHttpEndpoints()
    {
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json", TestContext.Current.CancellationToken);
        var json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.TryGetProperty("openapi", out _));
        Assert.DoesNotContain("/poc/", json, StringComparison.Ordinal);
        Assert.DoesNotContain("/driver/positions", json, StringComparison.Ordinal);
    }
}
