using System.Net;
using System.Text.Json.Nodes;
using MiBus.Application.Common;
using MiBus.Application.Routes;
using MiBus.Domain.Routes;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

public sealed class RouteConcurrencyTests(PostgresFixture database)
{
    private const double Longitude = -66.20;
    private const double Latitude = -17.38;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task RowVersion_IsReturnedWhenCreatingCopyingAndReading()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var setup = await SetUpAsync(api, client);
        var draft = await CreateDraftAsync(client, setup);
        var loaded = await DetailAsync(client, setup, draft.Id);
        using var publishResponse = await client.PostAsAsync($"/admin/routes/{draft.Id}/publish", setup.Admin, _ct, new { rowVersion = draft.RowVersion });
        var published = (await publishResponse.ExpectAsync<PublishRouteResponse>(HttpStatusCode.OK, _ct)).Route;
        using var copied = await client.PostAsAsync($"/admin/routes/{draft.Id}/draft", setup.Admin, _ct);
        var copy = await copied.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);

        Assert.NotEqual(0u, draft.RowVersion);
        Assert.Equal(draft.RowVersion, loaded.RowVersion);
        Assert.NotEqual(draft.RowVersion, published.RowVersion);
        Assert.Equal(published.RowVersion, (await DetailAsync(client, setup, draft.Id)).RowVersion);
        Assert.NotEqual(0u, copy.RowVersion);
        Assert.Equal(copy.RowVersion, (await DetailAsync(client, setup, copy.Id)).RowVersion);
    }

    [Fact]
    public async Task Update_RequiresTheCurrentRowVersion_AndReturnsTheNewOne()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var setup = await SetUpAsync(api, client);
        var draft = await CreateDraftAsync(client, setup);
        var path = $"/admin/routes/{draft.Id}";

        using var withoutRowVersion = await client.PutAsAsync(path, setup.Admin, _ct, Body(1500, rowVersion: null));
        using var zeroRowVersion = await client.PutAsAsync(path, setup.Admin, _ct, Body(1500, rowVersion: 0));
        using var first = await client.PutAsAsync(path, setup.Admin, _ct, Body(1500, draft.RowVersion));
        var saved = await first.ExpectAsync<RouteResponse>(HttpStatusCode.OK, _ct);
        using var stale = await client.PutAsAsync(path, setup.Admin, _ct, Body(2500, draft.RowVersion));

        Assert.Equal(HttpStatusCode.BadRequest, withoutRowVersion.StatusCode);
        await AssertRowVersionRequiredAsync(zeroRowVersion);
        Assert.NotEqual(draft.RowVersion, saved.RowVersion);
        await AssertConcurrencyConflictAsync(stale);
        var current = await DetailAsync(client, setup, draft.Id);
        Assert.Equal(saved.RowVersion, current.RowVersion);
        Assert.Equal(saved.LengthM, current.LengthM);
        Assert.Equal(saved.Geometry.Coordinates.Count, current.Geometry.Coordinates.Count);
    }

    [Fact]
    public async Task Update_OnlyTheLandmarks_ChangesTheRowVersion()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var setup = await SetUpAsync(api, client);
        var draft = await CreateDraftAsync(client, setup);
        var path = $"/admin/routes/{draft.Id}";

        using var first = await client.PutAsAsync(path, setup.Admin, _ct, Body(1000, draft.RowVersion, "Plaza"));
        var withLandmark = await first.ExpectAsync<RouteResponse>(HttpStatusCode.OK, _ct);
        using var second = await client.PutAsAsync(path, setup.Admin, _ct, Body(1000, withLandmark.RowVersion, "Mercado"));
        var renamed = await second.ExpectAsync<RouteResponse>(HttpStatusCode.OK, _ct);
        using var stale = await client.PutAsAsync(path, setup.Admin, _ct, Body(1000, withLandmark.RowVersion, "Terminal"));

        Assert.Equal(draft.LengthM, renamed.LengthM);
        Assert.NotEqual(draft.RowVersion, withLandmark.RowVersion);
        Assert.NotEqual(withLandmark.RowVersion, renamed.RowVersion);
        await AssertConcurrencyConflictAsync(stale);
        Assert.Equal("Mercado", Assert.Single((await DetailAsync(client, setup, draft.Id)).Landmarks).Name);
    }

    [Fact]
    public async Task Update_TwoEditsWithTheSameRowVersionAtOnce_OnlyOneWins()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var setup = await SetUpAsync(api, client);
        var draft = await CreateDraftAsync(client, setup);
        var path = $"/admin/routes/{draft.Id}";

        var responses = await Task.WhenAll(
            client.PutAsAsync(path, setup.Admin, _ct, Body(1500, draft.RowVersion)),
            client.PutAsAsync(path, setup.Admin, _ct, Body(2500, draft.RowVersion)));

        try
        {
            var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            await AssertConcurrencyConflictAsync(Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK));
            var saved = await winner.ExpectAsync<RouteResponse>(HttpStatusCode.OK, _ct);
            var current = await DetailAsync(client, setup, draft.Id);
            Assert.Equal(saved.RowVersion, current.RowVersion);
            Assert.Equal(saved.LengthM, current.LengthM);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task ChangingAPublishedRoute_WithAStaleRowVersion_IsAConflictNotAConcurrencyConflict()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var setup = await SetUpAsync(api, client);
        var draft = await CreateDraftAsync(client, setup);
        var path = $"/admin/routes/{draft.Id}";
        using var publishResponse = await client.PostAsAsync($"{path}/publish", setup.Admin, _ct, new { rowVersion = draft.RowVersion });
        await publishResponse.ExpectAsync<PublishRouteResponse>(HttpStatusCode.OK, _ct);

        using var edit = await client.PutAsAsync(path, setup.Admin, _ct, Body(1500, draft.RowVersion));
        using var delete = await client.DeleteAsAsync($"{path}?rowVersion={draft.RowVersion}", setup.Admin, _ct);

        Assert.Equal("conflict", (await edit.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        Assert.Equal("conflict", (await delete.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        Assert.Equal(RouteStatus.Published, (await DetailAsync(client, setup, draft.Id)).Status);
    }

    [Fact]
    public async Task Delete_RequiresTheCurrentRowVersion_AndRemovesTheLandmarks()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var setup = await SetUpAsync(api, client);
        var draft = await CreateDraftAsync(client, setup);
        var path = $"/admin/routes/{draft.Id}";
        using var edited = await client.PutAsAsync(path, setup.Admin, _ct, Body(1000, draft.RowVersion, "Plaza"));
        var saved = await edited.ExpectAsync<RouteResponse>(HttpStatusCode.OK, _ct);

        using var withoutRowVersion = await client.DeleteAsAsync(path, setup.Admin, _ct);
        using var zeroRowVersion = await client.DeleteAsAsync($"{path}?rowVersion=0", setup.Admin, _ct);
        using var stale = await client.DeleteAsAsync($"{path}?rowVersion={draft.RowVersion}", setup.Admin, _ct);
        await AssertRowVersionRequiredAsync(withoutRowVersion);
        await AssertRowVersionRequiredAsync(zeroRowVersion);
        await AssertConcurrencyConflictAsync(stale);
        Assert.Equal((1L, 1L), await CountRowsAsync(draft.Id));

        using var deleted = await client.DeleteAsAsync($"{path}?rowVersion={saved.RowVersion}", setup.Admin, _ct);
        using var gone = await client.GetAsAsync(path, setup.Admin, _ct);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        Assert.Equal((0L, 0L), await CountRowsAsync(draft.Id));
    }

    [Fact]
    public async Task Publish_RequiresTheCurrentRowVersion()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var setup = await SetUpAsync(api, client);
        var draft = await CreateDraftAsync(client, setup);
        using var edited = await client.PutAsAsync($"/admin/routes/{draft.Id}", setup.Admin, _ct, Body(1500, draft.RowVersion));
        var saved = await edited.ExpectAsync<RouteResponse>(HttpStatusCode.OK, _ct);
        var publish = $"/admin/routes/{draft.Id}/publish";

        using var withoutRowVersion = await client.PostAsAsync(publish, setup.Admin, _ct);
        using var zeroRowVersion = await client.PostAsAsync(publish, setup.Admin, _ct, new { rowVersion = 0u });
        using var stale = await client.PostAsAsync(publish, setup.Admin, _ct, new { rowVersion = draft.RowVersion });
        Assert.Equal(HttpStatusCode.BadRequest, withoutRowVersion.StatusCode);
        await AssertRowVersionRequiredAsync(zeroRowVersion);
        await AssertConcurrencyConflictAsync(stale);
        Assert.Equal("Draft", await database.AdminScalarAsync<string>("SELECT status FROM routes WHERE id = @id", draft.Id, _ct));
        Assert.Equal(0L, await database.CountAuditAsync("route.published", draft.Id, _ct));

        using var current = await client.PostAsAsync(publish, setup.Admin, _ct, new { rowVersion = saved.RowVersion });
        var published = (await current.ExpectAsync<PublishRouteResponse>(HttpStatusCode.OK, _ct)).Route;
        using var again = await client.PostAsAsync(publish, setup.Admin, _ct, new { rowVersion = published.RowVersion });
        using var missing = await client.PostAsAsync($"/admin/routes/{Guid.CreateVersion7()}/publish", setup.Admin, _ct, new { rowVersion = 1u });

        Assert.Equal(RouteStatus.Published, published.Status);
        Assert.NotEqual(saved.RowVersion, published.RowVersion);
        Assert.Equal("conflict", (await again.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(1L, await database.CountAuditAsync("route.published", draft.Id, _ct));
    }

    [Fact]
    public async Task PublishedByName_ShowsWhoPublished_AndIsNullForDraftsAndPublishersOfAnotherCentral()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var setup = await SetUpAsync(api, client);
        var publisherName = "Rosa Choque " + TestData.Unique(4);
        await RenameAsync(setup.Admin.User.Id, publisherName);
        var draft = await CreateDraftAsync(client, setup);
        using var publishResponse = await client.PostAsAsync($"/admin/routes/{draft.Id}/publish", setup.Admin, _ct, new { rowVersion = draft.RowVersion });
        var published = (await publishResponse.ExpectAsync<PublishRouteResponse>(HttpStatusCode.OK, _ct)).Route;
        using var copied = await client.PostAsAsync($"/admin/routes/{draft.Id}/draft", setup.Admin, _ct);
        var nextDraft = await copied.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);
        var otherTenant = await database.CreateTenantAsync(_ct);
        var foreignAdmin = await api.SignInAsAsync(client, otherTenant.Id, "TenantAdmin", _ct);
        var otherLine = await database.CreateLineAsync(_ct, setup.Admin.User.TenantId);
        var foreignPublished = await database.InsertRouteAsync(
            otherLine, "Outbound", "Draft", 1, RouteTestData.Wkt(RouteTestData.NorthwardLine(Longitude, Latitude, 1000)), _ct);
        await PublishAsAsync(foreignPublished, foreignAdmin.User.Id);

        using var list = await client.GetAsAsync("/admin/routes?pageSize=100", setup.Admin, _ct);
        var names = (await list.ExpectAsync<PagedResult<RouteSummaryResponse>>(HttpStatusCode.OK, _ct)).Items
            .ToDictionary(r => r.Id, r => r.PublishedByName);

        Assert.Equal(publisherName, published.PublishedByName);
        Assert.Null(nextDraft.PublishedByName);
        Assert.Equal(3, names.Count);
        Assert.Equal(publisherName, names[draft.Id]);
        Assert.Null(names[nextDraft.Id]);
        Assert.Null(names[foreignPublished]);
        Assert.Equal(publisherName, (await DetailAsync(client, setup, draft.Id)).PublishedByName);
        Assert.Null((await DetailAsync(client, setup, nextDraft.Id)).PublishedByName);
        var foreign = await DetailAsync(client, setup, foreignPublished);
        Assert.Equal(foreignAdmin.User.Id, foreign.PublishedBy);
        Assert.Null(foreign.PublishedByName);
    }

    private static JsonObject Body(double lengthM, uint? rowVersion, string? landmark = null)
    {
        var coordinates = RouteTestData.NorthwardLine(Longitude, Latitude, lengthM);
        var body = new JsonObject
        {
            ["geometry"] = new JsonObject
            {
                ["type"] = "LineString",
                ["coordinates"] = new JsonArray([.. coordinates.Select(c => (JsonNode)new JsonArray(c[0], c[1]))]),
            },
        };
        if (landmark is not null)
        {
            body["landmarks"] = new JsonArray(new JsonObject
            {
                ["name"] = landmark,
                ["point"] = new JsonObject { ["type"] = "Point", ["coordinates"] = new JsonArray(coordinates[1][0], coordinates[1][1]) },
            });
        }

        if (rowVersion is { } value)
        {
            body["rowVersion"] = value;
        }

        return body;
    }

    private async Task<RouteSetup> SetUpAsync(IdentityApiFactory api, HttpClient client)
    {
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var line = await database.CreateLineAsync(_ct, tenant.Id);
        return new RouteSetup(admin, line.LineId);
    }

    private async Task<RouteResponse> CreateDraftAsync(HttpClient client, RouteSetup setup)
    {
        var body = Body(1000, rowVersion: null);
        body["lineId"] = setup.LineId;
        body["direction"] = "Outbound";
        using var created = await client.PostAsAsync("/admin/routes", setup.Admin, _ct, body);
        return await created.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);
    }

    private async Task<RouteResponse> DetailAsync(HttpClient client, RouteSetup setup, Guid id)
    {
        using var response = await client.GetAsAsync($"/admin/routes/{id}", setup.Admin, _ct);
        return await response.ExpectAsync<RouteResponse>(HttpStatusCode.OK, _ct);
    }

    private async Task<(long Routes, long Landmarks)> CountRowsAsync(Guid id) =>
        (await database.AdminScalarAsync<long>("SELECT count(*) FROM routes WHERE id = @id", id, _ct),
         await database.AdminScalarAsync<long>("SELECT count(*) FROM route_landmarks WHERE route_id = @id", id, _ct));

    private async Task RenameAsync(Guid userId, string fullName)
    {
        await using var command = database.Admin.CreateCommand("UPDATE users SET full_name = @name WHERE id = @id");
        command.Parameters.AddWithValue("id", userId);
        command.Parameters.AddWithValue("name", fullName);
        await command.ExecuteNonQueryAsync(_ct);
    }

    private async Task PublishAsAsync(Guid routeId, Guid userId)
    {
        await using var command = database.Admin.CreateCommand(
            "UPDATE routes SET status = 'Published', published_at = now(), published_by = @user WHERE id = @id");
        command.Parameters.AddWithValue("id", routeId);
        command.Parameters.AddWithValue("user", userId);
        await command.ExecuteNonQueryAsync(_ct);
    }

    private async Task AssertRowVersionRequiredAsync(HttpResponseMessage response)
    {
        var problem = await response.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("rowVersion", out _), problem.ToString());
    }

    private async Task AssertConcurrencyConflictAsync(HttpResponseMessage response)
    {
        var problem = await response.ExpectProblemAsync(HttpStatusCode.Conflict, _ct);
        Assert.Equal("concurrency-conflict", problem.GetProperty("type").GetString());
        Assert.Equal("Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.", problem.GetProperty("detail").GetString());
    }

    private sealed record RouteSetup(SignedInUser Admin, Guid LineId);
}
