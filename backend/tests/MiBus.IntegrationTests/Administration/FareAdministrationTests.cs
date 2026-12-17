using System.Data.Common;
using System.Net;
using System.Text.Json;
using MiBus.Application.Common;
using MiBus.Application.Fares;
using MiBus.Application.Organization;
using MiBus.Application.Zones;
using MiBus.Domain.Fares;
using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.IntegrationTests.Administration;

public sealed class FareAdministrationTests(PostgresFixture database)
{
    private const double Longitude = -66.40;
    private const double Latitude = -17.65;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Fares_DraftPublishScheduleArchiveAndSupersede_FollowTheLifecycle_WithAComputedValidity()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var setup = await SetUpAsync(api, client, withRouteThroughFirstZone: true);
        var (admin, lineId, cercado, quillacollo) = setup;

        using var created = await client.PostAsAsync("/admin/fares", admin, _ct, new { lineId });
        var draft = await created.ExpectAsync<FareTableResponse>(HttpStatusCode.Created, _ct);
        using var secondDraft = await client.PostAsAsync("/admin/fares", admin, _ct, new { lineId });
        Assert.Equal($"/admin/fares/{draft.Id}", created.Headers.Location?.OriginalString);
        Assert.Equal((FareTableStatus.Draft, FareTableState.Draft, 1), (draft.Status, draft.State, draft.Version));
        Assert.Equal([PassengerCategory.General, PassengerCategory.Student, PassengerCategory.Senior], draft.Categories.Select(c => c.Category));
        Assert.Empty(draft.Rules);
        Assert.Equal("conflict", (await secondDraft.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());

        using var emptyPublish = await client.PublishFareAsync(draft.Id, admin, _ct);
        Assert.Equal("business-rule", (await emptyPublish.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct)).GetProperty("type").GetString());

        using var past = await client.PutFareAsync(draft.Id, admin, _ct, Matrix(cercado, quillacollo, 300, 450, api.Clock.Now.AddHours(-1)));
        Assert.Equal(HttpStatusCode.OK, past.StatusCode);
        using var retroactive = await client.PublishFareAsync(draft.Id, admin, _ct);
        Assert.Contains("pasado", (await retroactive.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct)).GetProperty("detail").GetString(), StringComparison.Ordinal);

        using var saved = await client.PutFareAsync(draft.Id, admin, _ct, Matrix(cercado, quillacollo, 300, 450, null));
        var edited = await saved.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);
        Assert.Equal(3, edited.Rules.Count);
        Assert.All(edited.Rules, r => Assert.True(r.OriginZoneId.CompareTo(r.DestinationZoneId) <= 0));
        Assert.Contains(edited.Rules, r => r.OriginZoneName == "Cercado" && r.DestinationZoneName == "Quillacollo" && r.AmountCents == 450);

        using var publishResponse = await client.PublishFareAsync(draft.Id, admin, _ct);
        var published = await publishResponse.ExpectAsync<PublishFareTableResponse>(HttpStatusCode.OK, _ct);
        var v1 = published.FareTable;
        Assert.Equal((FareTableStatus.Published, FareTableState.Current, (Guid?)admin.User.Id), (v1.Status, v1.State, v1.PublishedBy));
        Assert.Equal(api.Clock.Now, v1.EffectiveFrom);
        Assert.Null(v1.EffectiveUntil);
        var warning = Assert.Single(published.Warnings);
        Assert.Equal((FareWarningCodes.ZoneOffRoute, true), (warning.Code, warning.Message.Contains("«Quillacollo»", StringComparison.Ordinal)));
        Assert.Equal(6, v1.Rules.Count);
        Assert.Equal(
            [(PassengerCategory.General, (int?)300), (PassengerCategory.Student, 150), (PassengerCategory.Senior, null)],
            v1.Rules.Where(r => r.OriginZoneId == r.DestinationZoneId).OrderBy(r => r.Category).Select(r => (r.Category, r.AmountCents)));
        Assert.Equal(
            [(PassengerCategory.General, (int?)450), (PassengerCategory.Student, 230), (PassengerCategory.Senior, 400)],
            v1.Rules.Where(r => r.OriginZoneId != r.DestinationZoneId).OrderBy(r => r.Category).Select(r => (r.Category, r.AmountCents)));

        using var editPublished = await client.PutFareAsync(v1.Id, admin, _ct, Matrix(cercado, quillacollo, 1, 1, null));
        using var deletePublished = await client.DeleteFareAsync(v1.Id, admin, _ct);
        using var publishAgain = await client.PublishFareAsync(v1.Id, admin, _ct);
        using var archiveCurrent = await client.PostAsAsync($"/admin/fares/{v1.Id}/archive", admin, _ct);
        foreach (var response in new[] { editPublished, deletePublished, publishAgain, archiveCurrent })
        {
            Assert.Equal("conflict", (await response.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        }

        var scheduledFrom = Microseconds(api.Clock.Now.AddDays(2));
        var v2 = await CopyAndPublishAsync(client, admin, lineId, v1.Id, Matrix(cercado, quillacollo, 350, 450, scheduledFrom));
        Assert.Equal((2, FareTableState.Scheduled, (DateTimeOffset?)scheduledFrom), (v2.Version, v2.State, v2.EffectiveFrom));

        var states = await ListAsync(client, admin, lineId);
        Assert.Equal([(2, FareTableState.Scheduled, (DateTimeOffset?)null), (1, FareTableState.Current, scheduledFrom)], states);

        using var third = await client.PostAsAsync("/admin/fares", admin, _ct, new { lineId, copyFromId = v1.Id });
        var v3 = await third.ExpectAsync<FareTableResponse>(HttpStatusCode.Created, _ct);
        using var blocked = await client.PublishFareAsync(v3.Id, admin, _ct);
        Assert.Contains("programada", (await blocked.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        using var deleted = await client.DeleteFareAsync(v3.Id, admin, _ct);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        using var archive = await client.PostAsAsync($"/admin/fares/{v2.Id}/archive", admin, _ct);
        Assert.Equal((FareTableStatus.Archived, FareTableState.Archived), Pair(await archive.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct)));

        var v3Again = await CopyAndPublishAsync(client, admin, lineId, v1.Id, Matrix(cercado, quillacollo, 320, 450, Microseconds(api.Clock.Now.AddDays(1))));
        Assert.Equal((3, FareTableState.Scheduled), (v3Again.Version, v3Again.State));
        api.Clock.Advance(TimeSpan.FromDays(1));
        admin = admin with { Cookies = await client.SignInAsync(api, admin.User, _ct) };

        Assert.Equal(
            [(3, FareTableState.Current, (DateTimeOffset?)null), (2, FareTableState.Archived, null), (1, FareTableState.Superseded, v3Again.EffectiveFrom)],
            await ListAsync(client, admin, lineId));

        var audit1 = await database.AuditAsync(v1.Id, _ct);
        var audit2 = await database.AuditAsync(v2.Id, _ct);
        var audit3 = await database.AuditAsync(v3Again.Id, _ct);
        Assert.Equal(["fare_table.published"], audit1.Select(a => a.Action));
        Assert.Equal(["fare_table.published", "fare_table.archived"], audit2.Select(a => a.Action));
        Assert.Contains($"\"lineId\": \"{lineId}\"", audit1[0].Data, StringComparison.Ordinal);
        Assert.Contains("\"previousVersion\": null", audit1[0].Data, StringComparison.Ordinal);
        Assert.Contains("\"previousVersion\": 1", audit3[0].Data, StringComparison.Ordinal);
        Assert.Contains("\"afterCents\": 320", audit3[0].Data, StringComparison.Ordinal);
        Assert.Contains("\"beforeCents\": 300", audit3[0].Data, StringComparison.Ordinal);
        Assert.DoesNotContain("\"beforeCents\": 450", audit3[0].Data, StringComparison.Ordinal);
        Assert.Empty(await database.AuditAsync(v3.Id, _ct));
    }

    [Fact]
    public async Task Fares_InvalidMatrices_Return400NamingTheField()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (admin, lineId, cercado, quillacollo) = await SetUpAsync(api, client, withRouteThroughFirstZone: false);
        using var archivedZoneResponse = await client.PostAsAsync("/admin/zones", admin, _ct, new
        {
            name = "Archivada",
            geometry = FareTestData.PolygonBody(FareTestData.Square(Longitude, Latitude, 1000, eastM: 6000)),
        });
        var archivedZone = (await archivedZoneResponse.ExpectAsync<ZoneResponse>(HttpStatusCode.Created, _ct)).Id;
        (await client.PostAsAsync($"/admin/zones/{archivedZone}/archive", admin, _ct)).Dispose();
        using var created = await client.PostAsAsync("/admin/fares", admin, _ct, new { lineId });
        var draft = await created.ExpectAsync<FareTableResponse>(HttpStatusCode.Created, _ct);
        var general = new { category = "General", calculation = "FixedAmount" };
        var discount = new { category = "Student", calculation = "DiscountPercent", discountPercent = (int?)50 };

        var cases = new (object Body, string Field)[]
        {
            (new { categories = new[] { general }, rules = new[] { Rule(cercado, quillacollo, "General", 400), Rule(quillacollo, cercado, "General", 450) } }, "rules"),
            (new { categories = new object[] { general, discount }, rules = new[] { Rule(cercado, cercado, "Student", 150) } }, "rules"),
            (new { categories = new[] { general }, rules = new[] { Rule(cercado, cercado, "General", 0) } }, "rules[0].amountCents"),
            (new { categories = new[] { general }, rules = new[] { Rule(cercado, archivedZone, "General", 300) } }, "rules[0].destinationZoneId"),
            (new { categories = new[] { general }, rules = new[] { Rule(Guid.NewGuid(), cercado, "General", 300) } }, "rules[0].originZoneId"),
            (new { categories = new[] { new { category = "General", calculation = "DiscountPercent", discountPercent = (int?)10 } }, rules = Array.Empty<object>() }, "categories[0].calculation"),
            (new { categories = new[] { new { category = "Senior", calculation = "DiscountPercent", discountPercent = (int?)101 } }, rules = Array.Empty<object>() }, "categories[0].discountPercent"),
            (new { categories = new object?[] { general, null }, rules = Array.Empty<object>() }, "categories[1]"),
            (new { categories = new[] { general }, rules = new object?[] { Rule(cercado, cercado, "General", 300), null } }, "rules[1]"),
        };

        foreach (var (body, field) in cases)
        {
            using var response = await client.PutFareAsync(draft.Id, admin, _ct, body);
            var problem = await response.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"{field}: {problem}");
        }

        using var withoutGeneral = await client.PutFareAsync(draft.Id, admin, _ct, new
        {
            categories = new[] { general },
            rules = new[] { Rule(cercado, cercado, "General", 300), Rule(cercado, quillacollo, "Senior", 200) },
        });
        Assert.Equal(HttpStatusCode.OK, withoutGeneral.StatusCode);
        using var incomplete = await client.PublishFareAsync(draft.Id, admin, _ct);
        var problemDetail = (await incomplete.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct)).GetProperty("detail").GetString();
        Assert.Contains("no tiene tarifa general", problemDetail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fares_EffectiveFromWithAnOffset_IsStoredInUtc()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (admin, lineId, cercado, quillacollo) = await SetUpAsync(api, client, withRouteThroughFirstZone: false);
        using var created = await client.PostAsAsync("/admin/fares", admin, _ct, new { lineId });
        var draft = await created.ExpectAsync<FareTableResponse>(HttpStatusCode.Created, _ct);
        var laPazMidnight = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.FromHours(-4));

        using var saved = await client.PutFareAsync(draft.Id, admin, _ct, Matrix(cercado, quillacollo, 300, 450, laPazMidnight));
        var table = await saved.ExpectAsync<FareTableResponse>(HttpStatusCode.OK, _ct);

        Assert.Equal(new DateTimeOffset(2026, 12, 10, 4, 0, 0, TimeSpan.Zero), table.EffectiveFrom);
        Assert.Equal(TimeSpan.Zero, table.EffectiveFrom!.Value.Offset);
        Assert.Equal("2026-12-10 04:00:00", await database.AdminScalarAsync<string>(
            "SELECT to_char(effective_from AT TIME ZONE 'UTC', 'YYYY-MM-DD HH24:MI:SS') FROM fare_tables WHERE id = @id", draft.Id, _ct));
    }

    [Fact]
    public async Task Fares_OperatorsCanRead_ButOnlyAdminsWrite_AndAnotherCentralGets404()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (admin, lineId, cercado, quillacollo) = await SetUpAsync(api, client, withRouteThroughFirstZone: false);
        var otherAdmin = await SignInAdminAsync(api, client);
        var operatorUser = await api.SignInAsAsync(client, admin.User.TenantId, "TenantOperator", _ct);
        using var created = await client.PostAsAsync("/admin/fares", admin, _ct, new { lineId });
        var draft = await created.ExpectAsync<FareTableResponse>(HttpStatusCode.Created, _ct);
        var matrix = WithRowVersion(Matrix(cercado, quillacollo, 300, 450, null), draft.RowVersion);

        using var operatorList = await client.GetAsAsync($"/admin/fares?lineId={lineId}", operatorUser, _ct);
        using var operatorDetail = await client.GetAsAsync($"/admin/fares/{draft.Id}", operatorUser, _ct);
        Assert.Equal(draft.Id, Assert.Single((await operatorList.ExpectAsync<PagedResult<FareTableSummaryResponse>>(HttpStatusCode.OK, _ct)).Items).Id);
        Assert.Equal(HttpStatusCode.OK, operatorDetail.StatusCode);

        var writes = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Put, $"/admin/fares/{draft.Id}", matrix),
            (HttpMethod.Delete, $"/admin/fares/{draft.Id}?rowVersion={draft.RowVersion}", null),
            (HttpMethod.Post, $"/admin/fares/{draft.Id}/publish", new { rowVersion = draft.RowVersion }),
            (HttpMethod.Post, $"/admin/fares/{draft.Id}/archive", new { }),
        };
        foreach (var (method, path, body) in writes)
        {
            using var asOperator = await client.SendAsAsync(method, path, operatorUser.Cookies, _ct, body);
            using var asForeign = await client.SendAsAsync(method, path, otherAdmin.Cookies, _ct, body);
            Assert.True(asOperator.StatusCode == HttpStatusCode.Forbidden, $"{method} {path} (operador) respondió {(int)asOperator.StatusCode}.");
            Assert.True(asForeign.StatusCode == HttpStatusCode.NotFound, $"{method} {path} (otra central) respondió {(int)asForeign.StatusCode}.");
        }

        using var operatorCreate = await client.PostAsAsync("/admin/fares", operatorUser, _ct, new { lineId });
        using var foreignDetail = await client.GetAsAsync($"/admin/fares/{draft.Id}", otherAdmin, _ct);
        using var foreignList = await client.GetAsAsync($"/admin/fares?lineId={lineId}", otherAdmin, _ct);
        using var foreignCreate = await client.PostAsAsync("/admin/fares", otherAdmin, _ct, new { lineId });
        using var foreignCopy = await client.PostAsAsync("/admin/fares", otherAdmin, _ct, new { lineId = await CreateLineAsync(client, otherAdmin), copyFromId = draft.Id });

        Assert.Equal(HttpStatusCode.Forbidden, operatorCreate.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreignDetail.StatusCode);
        Assert.Equal(0, (await foreignList.ExpectAsync<PagedResult<FareTableSummaryResponse>>(HttpStatusCode.OK, _ct)).Total);
        Assert.True((await foreignCreate.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("lineId", out _));
        Assert.True((await foreignCopy.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("copyFromId", out _));
    }

    [Fact]
    public async Task Fares_ConcurrentPublications_PublishOnce()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (admin, lineId, cercado, quillacollo) = await SetUpAsync(api, client, withRouteThroughFirstZone: false);
        using var created = await client.PostAsAsync("/admin/fares", admin, _ct, new { lineId });
        var draft = await created.ExpectAsync<FareTableResponse>(HttpStatusCode.Created, _ct);
        (await client.PutFareAsync(draft.Id, admin, _ct, Matrix(cercado, quillacollo, 300, 450, null))).Dispose();

        var rowVersion = await client.FareRowVersionAsync(draft.Id, admin, _ct);
        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            client.PostAsAsync($"/admin/fares/{draft.Id}/publish", admin, _ct, new { rowVersion })));

        try
        {
            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
            {
                Assert.Equal("conflict", (await response.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
            }
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }

        Assert.Equal(1L, await database.CountAuditAsync("fare_table.published", draft.Id, _ct));
        Assert.Equal(6L, await database.AdminScalarAsync<long>("SELECT count(*) FROM fare_rules WHERE fare_table_id = @id", draft.Id, _ct));
    }

    [Fact]
    public async Task Fares_EditingADraftThatGetsPublishedMeanwhile_Is409NeverA500()
    {
        var publisher = new PublishBeforeTheDraftIsLocked(database);
        await using var api = new IdentityApiFactory(
            database,
            configureServices: services => services.ConfigureDbContext<MiBusDbContext>(options => options.AddInterceptors(publisher)));
        using var client = api.CreateApiClient();
        var (admin, lineId, cercado, quillacollo) = await SetUpAsync(api, client, withRouteThroughFirstZone: false);
        using var created = await client.PostAsAsync("/admin/fares", admin, _ct, new { lineId });
        var draft = await created.ExpectAsync<FareTableResponse>(HttpStatusCode.Created, _ct);

        publisher.Arm(draft.Id);
        using var response = await client.PutFareAsync(draft.Id, admin, _ct, Matrix(cercado, quillacollo, 300, 450, null));

        Assert.True(publisher.Fired, "La publicación concurrente no se ejecutó.");
        Assert.Equal("conflict", (await response.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        Assert.Equal(0L, await database.AdminScalarAsync<long>("SELECT count(*) FROM fare_rules WHERE fare_table_id = @id", draft.Id, _ct));
    }

    private static object Rule(Guid origin, Guid destination, string category, int? amountCents) =>
        new { originZoneId = origin, destinationZoneId = destination, category, amountCents };

    private static object Matrix(Guid cercado, Guid quillacollo, int within, int between, DateTimeOffset? effectiveFrom) => new
    {
        effectiveFrom,
        categories = new object[]
        {
            new { category = "General", calculation = "FixedAmount" },
            new { category = "Student", calculation = "DiscountPercent", discountPercent = 50 },
            new { category = "Senior", calculation = "FixedAmount" },
        },
        rules = new[]
        {
            Rule(cercado, cercado, "General", within),
            Rule(quillacollo, cercado, "General", between),
            Rule(cercado, quillacollo, "Senior", 400),
        },
    };

    private static DateTimeOffset Microseconds(DateTimeOffset value) =>
        new(value.Ticks - (value.Ticks % 10), value.Offset);

    private static (FareTableStatus, FareTableState) Pair(FareTableResponse table) => (table.Status, table.State);

    private async Task<FareTableResponse> CopyAndPublishAsync(HttpClient client, SignedInUser admin, Guid lineId, Guid sourceId, object matrix)
    {
        using var copied = await client.PostAsAsync("/admin/fares", admin, _ct, new { lineId, copyFromId = sourceId });
        var copy = await copied.ExpectAsync<FareTableResponse>(HttpStatusCode.Created, _ct);
        Assert.Null(copy.EffectiveFrom);
        Assert.DoesNotContain(copy.Rules, r => r.Category == PassengerCategory.Student);
        (await client.PutFareAsync(copy.Id, admin, _ct, matrix)).Dispose();
        using var publish = await client.PublishFareAsync(copy.Id, admin, _ct);
        return (await publish.ExpectAsync<PublishFareTableResponse>(HttpStatusCode.OK, _ct)).FareTable;
    }

    private async Task<List<(int Version, FareTableState State, DateTimeOffset? Until)>> ListAsync(HttpClient client, SignedInUser admin, Guid lineId)
    {
        using var response = await client.GetAsAsync($"/admin/fares?lineId={lineId}", admin, _ct);
        var page = await response.ExpectAsync<PagedResult<FareTableSummaryResponse>>(HttpStatusCode.OK, _ct);
        return [.. page.Items.Select(t => (t.Version, t.State, t.EffectiveUntil))];
    }

    private async Task<(SignedInUser Admin, Guid LineId, Guid Cercado, Guid Quillacollo)> SetUpAsync(
        IdentityApiFactory api,
        HttpClient client,
        bool withRouteThroughFirstZone)
    {
        var admin = await SignInAdminAsync(api, client);
        var lineId = await CreateLineAsync(client, admin);
        var cercado = await CreateZoneAsync(client, admin, "Cercado", 0);
        var quillacollo = await CreateZoneAsync(client, admin, "Quillacollo", 3000);
        if (withRouteThroughFirstZone)
        {
            var route = RouteTestData.NorthwardLine(Longitude + RouteTestData.OffsetLongitude(Latitude, 500), Latitude - 0.002, 1500);
            await database.InsertRouteAsync(new TestLine(admin.User.TenantId!.Value, lineId), "Outbound", "Published", 1, RouteTestData.Wkt(route), _ct);
        }

        return (admin, lineId, cercado, quillacollo);
    }

    private async Task<Guid> CreateZoneAsync(HttpClient client, SignedInUser admin, string name, double eastM)
    {
        using var response = await client.PostAsAsync("/admin/zones", admin, _ct, new
        {
            name,
            geometry = FareTestData.PolygonBody(FareTestData.Square(Longitude, Latitude, 1000, eastM: eastM)),
        });
        return (await response.ExpectAsync<ZoneResponse>(HttpStatusCode.Created, _ct)).Id;
    }

    private async Task<SignedInUser> SignInAdminAsync(IdentityApiFactory api, HttpClient client)
    {
        var tenant = await database.CreateTenantAsync(_ct);
        return await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
    }

    private async Task<Guid> CreateLineAsync(HttpClient client, SignedInUser admin)
    {
        using var response = await client.PostAsAsync("/admin/lines", admin, _ct, new { code = "F" + TestData.Unique(4), name = "Línea de tarifas", color = "#123456" });
        return (await response.ExpectAsync<LineResponse>(HttpStatusCode.Created, _ct)).Id;
    }

    private static object WithRowVersion(object body, uint rowVersion)
    {
        var json = JsonSerializer.SerializeToNode(body, body.GetType())!.AsObject();
        json["rowVersion"] = rowVersion;
        return json;
    }

    private sealed class PublishBeforeTheDraftIsLocked(PostgresFixture database) : DbCommandInterceptor
    {
        private Guid _tableId;
        private int _armed;

        public bool Fired { get; private set; }

        public void Arm(Guid tableId)
        {
            _tableId = tableId;
            Interlocked.Exchange(ref _armed, 1);
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            await PublishIfArmedAsync(command, cancellationToken);
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            await PublishIfArmedAsync(command, cancellationToken);
            return result;
        }

        private async Task PublishIfArmedAsync(DbCommand command, CancellationToken cancellationToken)
        {
            if (!command.CommandText.Contains("FROM fare_tables", StringComparison.Ordinal)
                || !command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal)
                || Interlocked.Exchange(ref _armed, 0) == 0)
            {
                return;
            }

            await using var publish = database.Admin.CreateCommand(
                "UPDATE fare_tables SET status = 'Published', published_at = now(), effective_from = now() WHERE id = @id AND status = 'Draft'");
            publish.Parameters.AddWithValue("id", _tableId);
            Fired = await publish.ExecuteNonQueryAsync(cancellationToken) == 1;
        }
    }
}
