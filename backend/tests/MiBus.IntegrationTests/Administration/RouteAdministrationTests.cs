using System.Net;
using MiBus.Application.Common;
using MiBus.Application.Organization;
using MiBus.Application.Routes;
using MiBus.Domain.Routes;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

public sealed class RouteAdministrationTests(PostgresFixture database)
{
    private const double Longitude = -66.16;
    private const double Latitude = -17.40;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Routes_DraftPublishAndNewVersions_FollowTheLifecycle_AndPublicationsAreAudited()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var lineId = await CreateLineAsync(client, admin);
        var first = RouteTestData.NorthwardLine(Longitude, Latitude, 1200);
        var feature = new
        {
            type = "Feature",
            properties = new { name = "Ida" },
            geometry = new { type = "LineString", coordinates = first },
        };
        var landmarks = new[]
        {
            Landmark("Inicio", first[0][0] + RouteTestData.OffsetLongitude(Latitude, 40), first[0][1]),
            Landmark("Final", first[^1][0], first[^1][1]),
        };

        using var created = await client.PostAsAsync("/admin/routes", admin, _ct, new { lineId, direction = "Outbound", geometry = feature, landmarks });
        var draft = await created.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);
        using var secondDraft = await client.PostAsAsync("/admin/routes", admin, _ct, new { lineId, direction = "Outbound", geometry = LineString(first) });

        Assert.Equal($"/admin/routes/{draft.Id}", created.Headers.Location?.OriginalString);
        Assert.Equal((RouteStatus.Draft, 1, (DateTimeOffset?)null), (draft.Status, draft.Version, draft.PublishedAt));
        Assert.InRange(draft.LengthM, 1185, 1205);
        Assert.Equal(["Inicio", "Final"], draft.Landmarks.Select(l => l.Name));
        Assert.Equal(0, draft.Landmarks[0].ProgressM);
        Assert.Equal(draft.LengthM, draft.Landmarks[1].ProgressM);
        Assert.Empty(draft.Warnings);
        Assert.Equal("conflict", (await secondDraft.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());

        var longer = RouteTestData.NorthwardLine(Longitude, Latitude, 1500);
        var middle = Landmark("Medio", Longitude, Latitude + (750 / RouteTestData.MetersPerDegreeLatitude));
        using var updated = await client.PutAsAsync($"/admin/routes/{draft.Id}", admin, _ct, new { geometry = LineString(longer), rowVersion = draft.RowVersion, landmarks = new[] { middle } });
        var edited = await updated.ExpectAsync<RouteResponse>(HttpStatusCode.OK, _ct);
        Assert.InRange(edited.LengthM, 1480, 1505);
        Assert.Equal("Medio", Assert.Single(edited.Landmarks).Name);
        Assert.InRange(edited.Landmarks[0].ProgressM, 740, 760);

        using var publishResponse = await client.PostAsAsync($"/admin/routes/{draft.Id}/publish", admin, _ct, new { rowVersion = edited.RowVersion });
        var published = await publishResponse.ExpectAsync<PublishRouteResponse>(HttpStatusCode.OK, _ct);
        Assert.Equal((RouteStatus.Published, (Guid?)admin.User.Id), (published.Route.Status, published.Route.PublishedBy));
        Assert.NotNull(published.Route.PublishedAt);

        using var editPublished = await client.PutAsAsync(
            $"/admin/routes/{draft.Id}", admin, _ct, new { geometry = LineString(first), rowVersion = published.Route.RowVersion });
        using var deletePublished = await client.DeleteAsAsync($"/admin/routes/{draft.Id}?rowVersion={published.Route.RowVersion}", admin, _ct);
        Assert.Equal("conflict", (await editPublished.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        Assert.Equal("conflict", (await deletePublished.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());

        using var copied = await client.PostAsAsync($"/admin/routes/{draft.Id}/draft", admin, _ct);
        var version2 = await copied.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);
        using var copiedAgain = await client.PostAsAsync($"/admin/routes/{draft.Id}/draft", admin, _ct);
        Assert.Equal((RouteStatus.Draft, 2), (version2.Status, version2.Version));
        Assert.Equal(edited.Landmarks.Select(l => (l.Name, l.ProgressM)), version2.Landmarks.Select(l => (l.Name, l.ProgressM)));
        Assert.NotEqual(edited.Landmarks[0].Id, version2.Landmarks[0].Id);
        Assert.Equal(published.Route.Geometry.Coordinates.Select(c => (c[0], c[1])), version2.Geometry.Coordinates.Select(c => (c[0], c[1])));
        Assert.Equal(HttpStatusCode.Conflict, copiedAgain.StatusCode);

        using var publishSecond = await client.PostAsAsync($"/admin/routes/{version2.Id}/publish", admin, _ct, new { rowVersion = version2.RowVersion });
        await publishSecond.ExpectAsync<PublishRouteResponse>(HttpStatusCode.OK, _ct);
        using var archivedResponse = await client.GetAsAsync($"/admin/routes/{draft.Id}", admin, _ct);
        Assert.Equal(RouteStatus.Archived, (await archivedResponse.ExpectAsync<RouteResponse>(HttpStatusCode.OK, _ct)).Status);
        using var archivedList = await client.GetAsAsync($"/admin/routes?lineId={lineId}&status=Archived", admin, _ct);
        var onlyArchived = Assert.Single((await archivedList.ExpectAsync<PagedResult<RouteSummaryResponse>>(HttpStatusCode.OK, _ct)).Items);
        Assert.Equal((draft.Id, 1, 1), (onlyArchived.Id, onlyArchived.Version, onlyArchived.LandmarkCount));

        using var restored = await client.PostAsAsync($"/admin/routes/{draft.Id}/draft", admin, _ct);
        var version3 = await restored.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);
        using var deleted = await client.DeleteAsAsync($"/admin/routes/{version3.Id}?rowVersion={version3.RowVersion}", admin, _ct);
        using var afterDelete = await client.GetAsAsync($"/admin/routes/{version3.Id}", admin, _ct);
        Assert.Equal(3, version3.Version);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, afterDelete.StatusCode);

        var firstAudit = await database.AuditAsync(draft.Id, _ct);
        Assert.Equal(["route.published", "route.archived"], firstAudit.Select(a => a.Action));
        Assert.Contains("\"version\": 1", firstAudit[1].Data, StringComparison.Ordinal);
        Assert.Contains("\"direction\": \"Outbound\"", firstAudit[1].Data, StringComparison.Ordinal);
        Assert.Contains($"\"lineId\": \"{lineId}\"", firstAudit[1].Data, StringComparison.Ordinal);
        Assert.Equal(["route.published"], (await database.AuditAsync(version2.Id, _ct)).Select(a => a.Action));
        Assert.Empty(await database.AuditAsync(version3.Id, _ct));
    }

    [Fact]
    public async Task Routes_InvalidGeometries_Return400NamingTheOffendingField()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var lineId = await CreateLineAsync(client, admin);
        var valid = RouteTestData.NorthwardLine(Longitude, Latitude, 1200);
        double[][] outside = [valid[0], [-67.5, Latitude], valid[2]];
        double[][] jump = [valid[0], [Longitude, Latitude + (1500 / RouteTestData.MetersPerDegreeLatitude)]];
        var shortRoute = RouteTestData.NorthwardLine(Longitude, Latitude, 300);
        var farLandmark = Landmark("Lejos", Longitude + RouteTestData.OffsetLongitude(Latitude, 300), Latitude);
        var outOfOrder = new[] { Landmark("Final", valid[^1][0], valid[^1][1]), Landmark("Inicio", valid[0][0], valid[0][1]) };

        var cases = new (object Body, string Field)[]
        {
            (new { lineId, direction = "Outbound", geometry = LineString(outside) }, "geometry.coordinates[1]"),
            (new { lineId, direction = "Outbound", geometry = LineString(jump) }, "geometry.coordinates[1]"),
            (new { lineId, direction = "Outbound", geometry = LineString(shortRoute) }, "geometry"),
            (new { lineId, direction = "Outbound", geometry = LineString([valid[0], valid[0]]) }, "geometry"),
            (new { lineId, direction = "Outbound", geometry = new { type = "Feature" } }, "geometry"),
            (new { lineId, direction = "Outbound", geometry = LineString(valid), landmarks = new[] { farLandmark } }, "landmarks[0].point"),
            (new { lineId, direction = "Outbound", geometry = LineString(valid), landmarks = outOfOrder }, "landmarks[1].point"),
            (new { lineId = Guid.NewGuid(), direction = "Outbound", geometry = LineString(valid) }, "lineId"),
            (new { lineId, direction = "Outbound", geometry = LineString(valid), landmarks = new object?[] { null } }, "landmarks[0]"),
        };

        foreach (var (body, field) in cases)
        {
            using var response = await client.PostAsAsync("/admin/routes", admin, _ct, body);
            var problem = await response.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"{field}: {problem}");
        }

        using var list = await client.GetAsAsync($"/admin/routes?lineId={lineId}", admin, _ct);
        Assert.Equal(0, (await list.ExpectAsync<PagedResult<RouteSummaryResponse>>(HttpStatusCode.OK, _ct)).Total);
    }

    [Fact]
    public async Task Routes_RacketShapesAndUnmatchedEndpoints_AreAcceptedWithWarnings()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var lineId = await CreateLineAsync(client, admin);
        double[][] racket =
        [
            Offset(0, 0), Offset(0, 400), Offset(0, 800), Offset(300, 800), Offset(300, 500), Offset(-200, 500),
        ];
        var farInbound = RouteTestData.NorthwardLine(Longitude + RouteTestData.OffsetLongitude(Latitude, 2000), Latitude, 1000);

        using var outbound = await client.PostAsAsync("/admin/routes", admin, _ct, new { lineId, direction = "Outbound", geometry = LineString(racket) });
        var racketRoute = await outbound.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);
        using var inbound = await client.PostAsAsync("/admin/routes", admin, _ct, new { lineId, direction = "Inbound", geometry = LineString(farInbound) });
        var inboundRoute = await inbound.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);
        using var publish = await client.PostAsAsync($"/admin/routes/{racketRoute.Id}/publish", admin, _ct, new { rowVersion = racketRoute.RowVersion });
        var published = await publish.ExpectAsync<PublishRouteResponse>(HttpStatusCode.OK, _ct);

        Assert.Contains(racketRoute.Warnings, w => w.Code == RouteWarningCodes.SelfIntersection);
        Assert.Equal(2, inboundRoute.Warnings.Count(w => w.Code == RouteWarningCodes.EndpointsApart));
        Assert.Contains(published.Warnings, w => w.Code == RouteWarningCodes.SelfIntersection);
        Assert.Contains(published.Warnings, w => w.Code == RouteWarningCodes.EndpointsApart);
        Assert.Equal(published.Warnings, published.Route.Warnings);
    }

    [Fact]
    public async Task Routes_OfAnotherCentral_Are404_AndOperatorsCannotUseThem()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var otherAdmin = await SignInAdminAsync(api, client);
        var lineId = await CreateLineAsync(client, admin);
        var operatorUser = await api.SignInAsAsync(client, admin.User.TenantId, "TenantOperator", _ct);
        var geometry = LineString(RouteTestData.NorthwardLine(Longitude, Latitude, 1000));
        using var created = await client.PostAsAsync("/admin/routes", admin, _ct, new { lineId, direction = "Inbound", geometry });
        var route = await created.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);

        var foreignRequests = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, $"/admin/routes/{route.Id}", null),
            (HttpMethod.Put, $"/admin/routes/{route.Id}", new { geometry, rowVersion = route.RowVersion }),
            (HttpMethod.Delete, $"/admin/routes/{route.Id}?rowVersion={route.RowVersion}", null),
            (HttpMethod.Post, $"/admin/routes/{route.Id}/publish", new { rowVersion = route.RowVersion }),
            (HttpMethod.Post, $"/admin/routes/{route.Id}/draft", new { }),
        };
        foreach (var (method, path, body) in foreignRequests)
        {
            using var response = await client.SendAsAsync(method, path, otherAdmin.Cookies, _ct, body);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{method} {path} respondió {(int)response.StatusCode}.");
        }

        using var foreignLine = await client.PostAsAsync("/admin/routes", otherAdmin, _ct, new { lineId, direction = "Outbound", geometry });
        using var foreignList = await client.GetAsAsync($"/admin/routes?lineId={lineId}", otherAdmin, _ct);
        using var operatorList = await client.GetAsAsync("/admin/routes", operatorUser, _ct);
        using var operatorDetail = await client.GetAsAsync($"/admin/routes/{route.Id}", operatorUser, _ct);
        using var operatorCreate = await client.PostAsAsync("/admin/routes", operatorUser, _ct, new { lineId, direction = "Outbound", geometry });
        using var operatorUpdate = await client.PutAsAsync($"/admin/routes/{route.Id}", operatorUser, _ct, new { geometry, rowVersion = route.RowVersion });
        using var operatorDelete = await client.DeleteAsAsync($"/admin/routes/{route.Id}?rowVersion={route.RowVersion}", operatorUser, _ct);
        using var operatorPublish = await client.PostAsAsync($"/admin/routes/{route.Id}/publish", operatorUser, _ct, new { rowVersion = route.RowVersion });
        using var operatorCopy = await client.PostAsAsync($"/admin/routes/{route.Id}/draft", operatorUser, _ct);

        Assert.True((await foreignLine.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("lineId", out _));
        Assert.Equal(0, (await foreignList.ExpectAsync<PagedResult<RouteSummaryResponse>>(HttpStatusCode.OK, _ct)).Total);
        Assert.Equal(HttpStatusCode.Forbidden, operatorList.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, operatorDetail.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, operatorCreate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, operatorUpdate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, operatorDelete.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, operatorPublish.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, operatorCopy.StatusCode);
        using var after = await client.GetAsAsync($"/admin/routes/{route.Id}", admin, _ct);
        var unchanged = await after.ExpectAsync<RouteResponse>(HttpStatusCode.OK, _ct);
        Assert.Equal((RouteStatus.Draft, route.RowVersion), (unchanged.Status, unchanged.RowVersion));
    }

    [Fact]
    public async Task Routes_ConcurrentPublications_PublishOnce_AndArchiveThePreviousVersionOnce()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var lineId = await CreateLineAsync(client, admin);
        using var created = await client.PostAsAsync(
            "/admin/routes", admin, _ct, new { lineId, direction = "Outbound", geometry = LineString(RouteTestData.NorthwardLine(Longitude, Latitude, 1000)) });
        var first = await created.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);
        (await client.PostAsAsync($"/admin/routes/{first.Id}/publish", admin, _ct, new { rowVersion = first.RowVersion })).Dispose();
        using var copied = await client.PostAsAsync($"/admin/routes/{first.Id}/draft", admin, _ct);
        var second = await copied.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => client.PostAsAsync($"/admin/routes/{second.Id}/publish", admin, _ct, new { rowVersion = second.RowVersion })));

        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
            {
                var type = (await response.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString();
                Assert.Contains(type, new[] { "conflict", "concurrency-conflict" });
            }
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        await using var command = database.Admin.CreateCommand(
            "SELECT string_agg(version || ':' || status, ',' ORDER BY version) FROM routes WHERE line_id = @id");
        command.Parameters.AddWithValue("id", lineId);
        Assert.Equal("1:Archived,2:Published", await command.ExecuteScalarAsync(_ct));
        Assert.Equal(1L, await database.CountAuditAsync("route.archived", first.Id, _ct));
        Assert.Equal(1L, await database.CountAuditAsync("route.published", second.Id, _ct));
    }

    private static object LineString(double[][] coordinates) => new { type = "LineString", coordinates };

    private static object Landmark(string name, double longitude, double latitude) =>
        new { name, point = new { type = "Point", coordinates = new[] { longitude, latitude } } };

    private static double[] Offset(double eastM, double northM) =>
        [Longitude + RouteTestData.OffsetLongitude(Latitude, eastM), Latitude + (northM / RouteTestData.MetersPerDegreeLatitude)];

    private async Task<SignedInUser> SignInAdminAsync(IdentityApiFactory api, HttpClient client)
    {
        var tenant = await database.CreateTenantAsync(_ct);
        return await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
    }

    private async Task<Guid> CreateLineAsync(HttpClient client, SignedInUser admin)
    {
        using var response = await client.PostAsAsync("/admin/lines", admin, _ct, new { code = "R" + TestData.Unique(4), name = "Línea de rutas", color = "#123456" });
        return (await response.ExpectAsync<LineResponse>(HttpStatusCode.Created, _ct)).Id;
    }
}
