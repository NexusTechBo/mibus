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

    [Fact]
    public async Task Documents_HaveNoOneOfWithNull_AndNullableReferencesUseAnyOfReferenceOrNull()
    {
        var committed = await File.ReadAllTextAsync(FindCommittedDocument(), TestContext.Current.CancellationToken);
        await using var api = new TrackingApiFactory();
        using var client = api.CreateClient();
        var runtime = await client.GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        foreach (var json in new[] { committed, runtime })
        {
            using var document = JsonDocument.Parse(json);
            var unions = NullUnions(document.RootElement, "$").ToList();
            Assert.DoesNotContain(unions, union => union.Keyword == "oneOf");
            Assert.All(unions, union => Assert.True(IsReferenceOrNull(union.Alternatives), union.Path));
            var me = document.RootElement.GetProperty("components").GetProperty("schemas")
                .GetProperty("LoginResponse").GetProperty("properties").GetProperty("me");
            Assert.Equal("#/components/schemas/MeResponse", me.GetProperty("anyOf")[0].GetProperty("$ref").GetString());
            Assert.Contains(unions, union => union.Path.EndsWith("LoginResponse.properties.me.anyOf", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task CommittedDocument_DescribesTheSessionExpiryOnMeAndRefresh()
    {
        var committed = await File.ReadAllTextAsync(FindCommittedDocument(), TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(committed);
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var refreshResponses = document.RootElement.GetProperty("paths").GetProperty("/auth/refresh").GetProperty("post").GetProperty("responses");

        Assert.False(refreshResponses.TryGetProperty("204", out _));
        Assert.Equal(
            "#/components/schemas/RefreshResponse",
            refreshResponses.GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        foreach (var schema in new[] { "MeResponse", "RefreshResponse" })
        {
            var required = schemas.GetProperty(schema).GetProperty("required").EnumerateArray().Select(name => name.GetString()).ToList();
            var properties = schemas.GetProperty(schema).GetProperty("properties");
            Assert.Contains("sessionExpiresAt", required);
            Assert.Contains("sessionExpiresInSeconds", required);
            Assert.Equal("date-time", properties.GetProperty("sessionExpiresAt").GetProperty("format").GetString());
            Assert.Equal("int32", properties.GetProperty("sessionExpiresInSeconds").GetProperty("format").GetString());
        }
    }

    [Fact]
    public async Task CommittedDocument_DescribesGeoJsonWithConcreteTypesAndNoOneOf()
    {
        var committed = await File.ReadAllTextAsync(FindCommittedDocument(), TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(committed);
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");

        Assert.DoesNotContain("\"oneOf\"", committed, StringComparison.Ordinal);
        AssertGeometry(schemas, "LineStringGeometry", "GeoJsonLineStringType", "LineString", depth: 2);
        AssertGeometry(schemas, "PointGeometry", "GeoJsonPointType", "Point", depth: 1);
        AssertGeometry(schemas, "PolygonGeometry", "GeoJsonPolygonType", "Polygon", depth: 3);
        Assert.Equal(
            "#/components/schemas/PolygonGeometry",
            schemas.GetProperty("ZoneResponse").GetProperty("properties").GetProperty("geometry").GetProperty("$ref").GetString());
        Assert.Equal(
            "#/components/schemas/PolygonGeometry",
            schemas.GetProperty("CreateZoneRequest").GetProperty("properties").GetProperty("geometry").GetProperty("$ref").GetString());
        Assert.Equal(
            "#/components/schemas/PolygonGeometry",
            schemas.GetProperty("UpdateZoneRequest").GetProperty("properties").GetProperty("geometry").GetProperty("$ref").GetString());
        Assert.Equal(
            "#/components/schemas/LineStringGeometry",
            schemas.GetProperty("PublicRouteResponse").GetProperty("properties").GetProperty("geometry").GetProperty("$ref").GetString());
        Assert.Equal(
            "#/components/schemas/LineStringGeometry",
            schemas.GetProperty("RouteResponse").GetProperty("properties").GetProperty("geometry").GetProperty("$ref").GetString());
        Assert.Equal(
            "#/components/schemas/PointGeometry",
            schemas.GetProperty("PublicLandmarkResponse").GetProperty("properties").GetProperty("point").GetProperty("$ref").GetString());
        Assert.Equal(
            "#/components/schemas/LineStringInput",
            schemas.GetProperty("CreateRouteRequest").GetProperty("properties").GetProperty("geometry").GetProperty("$ref").GetString());
        Assert.Equal(
            ["LineString", "Feature"],
            schemas.GetProperty("GeoJsonLineStringInputType").GetProperty("enum").EnumerateArray().Select(value => value.GetString()));
    }

    [Theory]
    [InlineData("/admin/routes/{id}", "/admin/routes/{id}/publish", "PublishRouteRequest")]
    [InlineData("/admin/fares/{id}", "/admin/fares/{id}/publish", "PublishFareTableRequest")]
    public async Task CommittedDocument_RequiresTheRowVersionToDeleteAndPublishDrafts(string resource, string publish, string publishSchema)
    {
        var committed = await File.ReadAllTextAsync(FindCommittedDocument(), TestContext.Current.CancellationToken);
        using var document = JsonDocument.Parse(committed);
        var paths = document.RootElement.GetProperty("paths");
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");

        var rowVersion = Assert.Single(
            paths.GetProperty(resource).GetProperty("delete").GetProperty("parameters").EnumerateArray(),
            parameter => parameter.GetProperty("name").GetString() == "rowVersion");
        Assert.Equal("query", rowVersion.GetProperty("in").GetString());
        Assert.True(rowVersion.GetProperty("required").GetBoolean());
        Assert.Equal(
            $"#/components/schemas/{publishSchema}",
            paths.GetProperty(publish).GetProperty("post").GetProperty("requestBody").GetProperty("content")
                .GetProperty("application/json").GetProperty("schema").GetProperty("$ref").GetString());
        Assert.Contains("rowVersion", schemas.GetProperty(publishSchema).GetProperty("required").EnumerateArray().Select(value => value.GetString()));
    }

    private static void AssertGeometry(JsonElement schemas, string name, string typeSchema, string typeValue, int depth)
    {
        var properties = schemas.GetProperty(name).GetProperty("properties");
        Assert.Equal($"#/components/schemas/{typeSchema}", properties.GetProperty("type").GetProperty("$ref").GetString());
        Assert.Equal([typeValue], schemas.GetProperty(typeSchema).GetProperty("enum").EnumerateArray().Select(value => value.GetString()));
        var coordinates = properties.GetProperty("coordinates");
        for (var level = 0; level < depth; level++)
        {
            Assert.Equal("array", coordinates.GetProperty("type").GetString());
            coordinates = coordinates.GetProperty("items");
        }

        Assert.Equal("number", coordinates.GetProperty("type").GetString());
        Assert.Equal(["coordinates", "type"], schemas.GetProperty(name).GetProperty("required").EnumerateArray().Select(value => value.GetString()!).Order(StringComparer.Ordinal));
    }

    private static bool IsReferenceOrNull(JsonElement alternatives) =>
        alternatives.GetArrayLength() == 2
        && alternatives[0].TryGetProperty("$ref", out _)
        && alternatives[0].EnumerateObject().Count() == 1
        && alternatives[1].EnumerateObject().Select(p => p.Name).SequenceEqual(["enum"])
        && IsNullAlternative(alternatives[1]);

    private static IEnumerable<(string Path, string Keyword, JsonElement Alternatives)> NullUnions(JsonElement element, string path)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.Name is "oneOf" or "anyOf"
                    && property.Value.EnumerateArray().Any(IsNullAlternative))
                {
                    yield return ($"{path}.{property.Name}", property.Name, property.Value);
                }

                foreach (var nested in NullUnions(property.Value, $"{path}.{property.Name}"))
                {
                    yield return nested;
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in element.EnumerateArray())
            {
                foreach (var nested in NullUnions(item, $"{path}[{index++}]"))
                {
                    yield return nested;
                }
            }
        }
    }

    private static bool IsNullAlternative(JsonElement alternative) =>
        (alternative.TryGetProperty("type", out var type) && type.ValueKind == JsonValueKind.String && type.GetString() == "null")
        || (alternative.TryGetProperty("enum", out var values)
            && values.GetArrayLength() == 1
            && values[0].ValueKind == JsonValueKind.Null);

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
