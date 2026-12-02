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
        Assert.True(document.RootElement.GetProperty("paths").TryGetProperty("/auth/login", out _));
    }

    [Fact]
    public async Task CommittedDocument_IsOpenApi30_AndHasTheSamePathsAsTheRunningApi()
    {
        var committed = await File.ReadAllTextAsync(FindCommittedDocument(), TestContext.Current.CancellationToken);
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        var runtime = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        using var committedDocument = JsonDocument.Parse(committed);
        using var runtimeDocument = JsonDocument.Parse(runtime);

        Assert.StartsWith("3.0.", committedDocument.RootElement.GetProperty("openapi").GetString(), StringComparison.Ordinal);
        Assert.Equal(Paths(runtimeDocument), Paths(committedDocument));
        Assert.Contains("/driver/auth/login", Paths(committedDocument));
        Assert.DoesNotContain("/poc/", committed, StringComparison.Ordinal);
    }

    private static string[] Paths(JsonDocument document) =>
        [.. document.RootElement.GetProperty("paths").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)];

    private static string FindCommittedDocument()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "backend", "openapi", "v1.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("No se encontró backend/openapi/v1.json en los directorios superiores.");
    }
}
