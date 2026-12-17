using System.Net;
using System.Text.Json.Nodes;
using MiBus.Application.Common;
using MiBus.Application.Fares;
using MiBus.Domain.Fares;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

public sealed class FareConcurrencyTests(PostgresFixture database)
{
    private const double Longitude = -66.40;
    private const double Latitude = -17.65;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Update_RequiresTheCurrentRowVersion_AndReturnsTheNewOne()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fare = await SetUpAsync(api, client);
        var draft = await CreateDraftAsync(client, fare);
        var path = $"/admin/fares/{draft.Id}";
        using var detail = await client.GetAsAsync(path, fare.Admin, _ct);
        var loaded = await detail.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);

        using var withoutRowVersion = await client.PutAsAsync(path, fare.Admin, _ct, Matrix(fare, 300, rowVersion: null));
        using var zeroRowVersion = await client.PutAsAsync(path, fare.Admin, _ct, Matrix(fare, 300, rowVersion: 0));
        using var first = await client.PutAsAsync(path, fare.Admin, _ct, Matrix(fare, 300, loaded.RowVersion));
        var saved = await first.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);
        using var second = await client.PutAsAsync(path, fare.Admin, _ct, Matrix(fare, 320, saved.RowVersion));
        var resaved = await second.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);
        using var stale = await client.PutAsAsync(path, fare.Admin, _ct, Matrix(fare, 999, loaded.RowVersion));

        Assert.NotEqual(0u, loaded.RowVersion);
        Assert.Equal(draft.RowVersion, loaded.RowVersion);
        Assert.Equal(HttpStatusCode.BadRequest, withoutRowVersion.StatusCode);
        await AssertRowVersionRequiredAsync(zeroRowVersion);
        Assert.NotEqual(loaded.RowVersion, saved.RowVersion);
        Assert.NotEqual(saved.RowVersion, resaved.RowVersion);
        await AssertConcurrencyConflictAsync(stale);
        using var after = await client.GetAsAsync(path, fare.Admin, _ct);
        var current = await after.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);
        Assert.Equal(resaved.RowVersion, current.RowVersion);
        Assert.Equal([320, 490], GeneralAmounts(current));
    }

    [Fact]
    public async Task Update_TwoEditsWithTheSameRowVersionAtOnce_OnlyOneWins()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fare = await SetUpAsync(api, client);
        var draft = await CreateDraftAsync(client, fare);
        var path = $"/admin/fares/{draft.Id}";

        var responses = await Task.WhenAll(
            client.PutAsAsync(path, fare.Admin, _ct, Matrix(fare, 300, draft.RowVersion)),
            client.PutAsAsync(path, fare.Admin, _ct, Matrix(fare, 500, draft.RowVersion)));

        try
        {
            var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            await AssertConcurrencyConflictAsync(Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK));
            var saved = await winner.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);
            using var after = await client.GetAsAsync(path, fare.Admin, _ct);
            var current = await after.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);
            Assert.Equal(saved.RowVersion, current.RowVersion);
            Assert.Equal(GeneralAmounts(saved), GeneralAmounts(current));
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
    public async Task Publish_RequiresTheCurrentRowVersion()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fare = await SetUpAsync(api, client);
        var draft = await CreateDraftAsync(client, fare);
        using var edited = await client.PutAsAsync($"/admin/fares/{draft.Id}", fare.Admin, _ct, Matrix(fare, 300, draft.RowVersion));
        var saved = await edited.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);
        var publish = $"/admin/fares/{draft.Id}/publish";

        using var withoutRowVersion = await client.PostAsAsync(publish, fare.Admin, _ct);
        using var zeroRowVersion = await client.PostAsAsync(publish, fare.Admin, _ct, new { rowVersion = 0u });
        using var stale = await client.PostAsAsync(publish, fare.Admin, _ct, new { rowVersion = draft.RowVersion });
        Assert.Equal(HttpStatusCode.BadRequest, withoutRowVersion.StatusCode);
        await AssertRowVersionRequiredAsync(zeroRowVersion);
        await AssertConcurrencyConflictAsync(stale);
        Assert.Equal("Draft", await database.AdminScalarAsync<string>("SELECT status FROM fare_tables WHERE id = @id", draft.Id, _ct));
        Assert.Equal(0L, await database.CountAuditAsync("fare_table.published", draft.Id, _ct));

        using var current = await client.PostAsAsync(publish, fare.Admin, _ct, new { rowVersion = saved.RowVersion });
        var published = (await current.ExpectAsync<PublishFareTableResponse>(HttpStatusCode.OK, _ct)).FareTable;
        using var again = await client.PostAsAsync(publish, fare.Admin, _ct, new { rowVersion = published.RowVersion });
        using var missing = await client.PostAsAsync($"/admin/fares/{Guid.CreateVersion7()}/publish", fare.Admin, _ct, new { rowVersion = 1u });

        Assert.Equal(FareTableStatus.Published, published.Status);
        Assert.NotEqual(saved.RowVersion, published.RowVersion);
        Assert.Equal("conflict", (await again.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(1L, await database.CountAuditAsync("fare_table.published", draft.Id, _ct));
    }

    [Fact]
    public async Task Delete_RequiresTheCurrentRowVersion_AndRemovesCategoriesAndRules()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fare = await SetUpAsync(api, client);
        var draft = await CreateDraftAsync(client, fare);
        using var edited = await client.PutAsAsync($"/admin/fares/{draft.Id}", fare.Admin, _ct, Matrix(fare, 300, draft.RowVersion));
        var saved = await edited.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);
        var path = $"/admin/fares/{draft.Id}";

        using var stale = await client.DeleteAsAsync($"{path}?rowVersion={draft.RowVersion}", fare.Admin, _ct);
        using var withoutRowVersion = await client.DeleteAsAsync(path, fare.Admin, _ct);
        using var zeroRowVersion = await client.DeleteAsAsync($"{path}?rowVersion=0", fare.Admin, _ct);
        await AssertConcurrencyConflictAsync(stale);
        await AssertRowVersionRequiredAsync(withoutRowVersion);
        await AssertRowVersionRequiredAsync(zeroRowVersion);
        Assert.Equal((1L, 3L, 2L), await CountRowsAsync(draft.Id));

        using var deleted = await client.DeleteAsAsync($"{path}?rowVersion={saved.RowVersion}", fare.Admin, _ct);
        using var gone = await client.GetAsAsync(path, fare.Admin, _ct);

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
        Assert.Equal((0L, 0L, 0L), await CountRowsAsync(draft.Id));
    }

    [Fact]
    public async Task PublishedByName_ShowsWhoPublished_AndIsNullForDraftsAndUnknownPublishers()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var fare = await SetUpAsync(api, client);
        var publisherName = "Rosa Choque " + TestData.Unique(4);
        await RenameAsync(fare.Admin.User.Id, publisherName);
        var draft = await CreateDraftAsync(client, fare);
        using var edited = await client.PutAsAsync($"/admin/fares/{draft.Id}", fare.Admin, _ct, Matrix(fare, 300, draft.RowVersion));
        var saved = await edited.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);
        using var publishResponse = await client.PostAsAsync($"/admin/fares/{draft.Id}/publish", fare.Admin, _ct, new { rowVersion = saved.RowVersion });
        var published = (await publishResponse.ExpectAsync<PublishFareTableResponse>(HttpStatusCode.OK, _ct)).FareTable;
        using var copied = await client.PostAsAsync("/admin/fares", fare.Admin, _ct, new { lineId = fare.LineId, copyFromId = draft.Id });
        var nextDraft = await copied.ExpectAsync<FareTableResponse>(HttpStatusCode.Created, _ct);
        var otherLine = await database.CreateLineAsync(_ct, fare.Admin.User.TenantId);
        var anonymous = await database.InsertFareTableAsync(
            otherLine, "Published", 1, DateTimeOffset.UtcNow.AddDays(-1), _ct, FareTestData.FullSegment(fare.Cercado, fare.Cercado, 300));

        using var list = await client.GetAsAsync("/admin/fares?pageSize=100", fare.Admin, _ct);
        var names = (await list.ExpectAsync<PagedResult<FareTableSummaryResponse>>(HttpStatusCode.OK, _ct)).Items
            .ToDictionary(t => t.Id, t => t.PublishedByName);

        Assert.Equal(publisherName, published.PublishedByName);
        Assert.Null(nextDraft.PublishedByName);
        Assert.Equal(3, names.Count);
        Assert.Equal(publisherName, names[draft.Id]);
        Assert.Null(names[nextDraft.Id]);
        Assert.Null(names[anonymous]);
        Assert.Equal(publisherName, (await DetailAsync(client, fare, draft.Id)).PublishedByName);
        Assert.Null((await DetailAsync(client, fare, nextDraft.Id)).PublishedByName);
        Assert.Null((await DetailAsync(client, fare, anonymous)).PublishedByName);
    }

    private static JsonObject Matrix(FareSetup fare, int general, uint? rowVersion)
    {
        var body = new JsonObject
        {
            ["categories"] = new JsonArray(Category("General"), Category("Student"), Category("Senior")),
            ["rules"] = new JsonArray(Rule(fare.Cercado, fare.Cercado, general), Rule(fare.Cercado, fare.Quillacollo, general + 170)),
        };
        if (rowVersion is { } value)
        {
            body["rowVersion"] = value;
        }

        return body;
    }

    private static JsonObject Category(string category) => new() { ["category"] = category, ["calculation"] = "FixedAmount" };

    private static JsonObject Rule(Guid origin, Guid destination, int amountCents) => new()
    {
        ["originZoneId"] = origin,
        ["destinationZoneId"] = destination,
        ["category"] = "General",
        ["amountCents"] = amountCents,
    };

    private static List<int?> GeneralAmounts(FareTableResponse table) =>
        [.. table.Rules.Where(r => r.Category == PassengerCategory.General).Select(r => r.AmountCents).Order()];

    private async Task<FareSetup> SetUpAsync(IdentityApiFactory api, HttpClient client)
    {
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var line = await database.CreateLineAsync(_ct, tenant.Id);
        var cercado = await database.InsertZoneAsync(tenant.Id, "Cercado", FareTestData.Square(Longitude, Latitude, 1000), _ct);
        var quillacollo = await database.InsertZoneAsync(tenant.Id, "Quillacollo", FareTestData.Square(Longitude, Latitude, 1000, eastM: 3000), _ct);
        return new FareSetup(admin, line.LineId, cercado, quillacollo);
    }

    private async Task<FareTableResponse> CreateDraftAsync(HttpClient client, FareSetup fare)
    {
        using var created = await client.PostAsAsync("/admin/fares", fare.Admin, _ct, new { lineId = fare.LineId });
        return await created.ExpectAsync<FareTableResponse>(HttpStatusCode.Created, _ct);
    }

    private async Task<FareTableResponse> DetailAsync(HttpClient client, FareSetup fare, Guid id)
    {
        using var response = await client.GetAsAsync($"/admin/fares/{id}", fare.Admin, _ct);
        return await response.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);
    }

    private async Task<(long Tables, long Categories, long Rules)> CountRowsAsync(Guid id) =>
        (await database.AdminScalarAsync<long>("SELECT count(*) FROM fare_tables WHERE id = @id", id, _ct),
         await database.AdminScalarAsync<long>("SELECT count(*) FROM fare_categories WHERE fare_table_id = @id", id, _ct),
         await database.AdminScalarAsync<long>("SELECT count(*) FROM fare_rules WHERE fare_table_id = @id", id, _ct));

    private async Task RenameAsync(Guid userId, string fullName)
    {
        await using var command = database.Admin.CreateCommand("UPDATE users SET full_name = @name WHERE id = @id");
        command.Parameters.AddWithValue("id", userId);
        command.Parameters.AddWithValue("name", fullName);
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

    private sealed record FareSetup(SignedInUser Admin, Guid LineId, Guid Cercado, Guid Quillacollo);
}
