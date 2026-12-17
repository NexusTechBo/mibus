using System.Net;
using System.Text;
using MiBus.Api.Zones;
using MiBus.Application.Common;
using MiBus.Application.Organization;
using MiBus.Application.Zones;
using MiBus.Domain.Zones;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

public sealed class ZoneAdministrationTests(PostgresFixture database)
{
    private const double Longitude = -66.30;
    private const double Latitude = -17.60;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Zones_CreateUpdateAndArchive_AreAudited_AndNamesAreUniqueAmongActiveZones()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var square = FareTestData.Square(Longitude, Latitude, 1000);

        using var created = await client.PostAsAsync("/admin/zones", admin, _ct, new { name = "  Centro   Norte ", geometry = FareTestData.PolygonBody(square) });
        var zone = await created.ExpectAsync<ZoneResponse>(HttpStatusCode.Created, _ct);
        using var duplicate = await client.PostAsAsync("/admin/zones", admin, _ct, new
        {
            name = "centro norte",
            geometry = FareTestData.PolygonBody(FareTestData.Square(Longitude, Latitude, 1000, eastM: 3000)),
        });

        Assert.Equal($"/admin/zones/{zone.Id}", created.Headers.Location?.OriginalString);
        Assert.Equal(("Centro Norte", ZoneStatus.Active), (zone.Name, zone.Status));
        Assert.InRange(zone.AreaM2, 995_000, 1_005_000);
        Assert.Equal(5, Assert.Single(zone.Geometry.Coordinates).Count);
        await duplicate.ExpectDuplicateAsync("name", "Ya existe una zona activa con ese nombre.", _ct);

        using var renamed = await client.PutLatestAsAsync($"/admin/zones/{zone.Id}", admin, _ct, new { name = "Centro", geometry = FareTestData.PolygonBody(square) });
        using var unchanged = await client.PutLatestAsAsync($"/admin/zones/{zone.Id}", admin, _ct, new { name = "Centro", geometry = FareTestData.PolygonBody(square) });
        Assert.Equal("Centro", (await renamed.ExpectAsync<ZoneResponse>(HttpStatusCode.OK, _ct)).Name);
        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);

        using var list = await client.GetAsAsync("/admin/zones?q=cent&status=Active", admin, _ct);
        var page = await list.ExpectAsync<PagedResult<ZoneResponse>>(HttpStatusCode.OK, _ct);
        Assert.Equal(zone.Id, Assert.Single(page.Items).Id);

        using var archived = await client.PostAsAsync($"/admin/zones/{zone.Id}/archive", admin, _ct);
        Assert.Equal(ZoneStatus.Archived, (await archived.ExpectAsync<ZoneResponse>(HttpStatusCode.OK, _ct)).Status);
        using var editArchived = await client.PutLatestAsAsync($"/admin/zones/{zone.Id}", admin, _ct, new { name = "Otra", geometry = FareTestData.PolygonBody(square) });
        using var archiveAgain = await client.PostAsAsync($"/admin/zones/{zone.Id}/archive", admin, _ct);
        Assert.Equal("conflict", (await editArchived.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
        Assert.Equal(HttpStatusCode.Conflict, archiveAgain.StatusCode);

        using var recreated = await client.PostAsAsync("/admin/zones", admin, _ct, new { name = "Centro", geometry = FareTestData.PolygonBody(square) });
        Assert.Equal(HttpStatusCode.Created, recreated.StatusCode);

        var audit = await database.AuditAsync(zone.Id, _ct);
        Assert.Equal(["zone.created", "zone.updated", "zone.archived"], audit.Select(a => a.Action));
        Assert.Contains("\"name\": \"Centro\"", audit[1].Data, StringComparison.Ordinal);
        Assert.DoesNotContain("coordinates", audit[0].Data, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Zones_InvalidPolygons_Return400NamingTheField()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var square = FareTestData.Square(Longitude, Latitude, 1000);
        double[][] bowtie = [square[0], square[2], square[1], square[3], square[0]];
        double[][] outside = [square[0], [-67.5, Latitude], square[2], square[0]];
        var tiny = FareTestData.Square(Longitude, Latitude, 50);
        double[][] open = [square[0], square[1], square[2], square[3]];

        var cases = new (object Geometry, string Field)[]
        {
            (FareTestData.PolygonBody(bowtie), "geometry"),
            (FareTestData.PolygonBody(outside), "geometry.coordinates[0][1]"),
            (FareTestData.PolygonBody(tiny), "geometry"),
            (FareTestData.PolygonBody([square[0], square[1], square[0]]), "geometry"),
            (new { type = "Polygon", coordinates = new[] { square, tiny } }, "geometry"),
        };

        foreach (var (geometry, field) in cases)
        {
            using var response = await client.PostAsAsync("/admin/zones", admin, _ct, new { name = "Zona " + TestData.Unique(4), geometry });
            var problem = await response.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
            Assert.True(problem.GetProperty("errors").TryGetProperty(field, out _), $"{field}: {problem}");
        }

        using var closedForUs = await client.PostAsAsync("/admin/zones", admin, _ct, new { name = "Abierta", geometry = FareTestData.PolygonBody(open) });
        var zone = await closedForUs.ExpectAsync<ZoneResponse>(HttpStatusCode.Created, _ct);
        var ring = Assert.Single(zone.Geometry.Coordinates);
        Assert.Equal(ring[0], ring[^1]);
    }

    [Fact]
    public async Task Zones_OverlappingAnotherActiveZone_Is422_ButTouchingIsAllowed()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        using var first = await client.PostAsAsync("/admin/zones", admin, _ct, new { name = "Cercado", geometry = FareTestData.PolygonBody(FareTestData.Square(Longitude, Latitude, 1000)) });
        await first.ExpectAsync<ZoneResponse>(HttpStatusCode.Created, _ct);

        using var overlapping = await client.PostAsAsync("/admin/zones", admin, _ct, new
        {
            name = "Encimada",
            geometry = FareTestData.PolygonBody(FareTestData.Square(Longitude, Latitude, 1000, eastM: 600)),
        });
        using var touching = await client.PostAsAsync("/admin/zones", admin, _ct, new
        {
            name = "Quillacollo",
            geometry = FareTestData.PolygonBody(FareTestData.Square(Longitude, Latitude, 1000, eastM: 1000)),
        });
        var neighbour = await touching.ExpectAsync<ZoneResponse>(HttpStatusCode.Created, _ct);
        using var movedOnto = await client.PutLatestAsAsync($"/admin/zones/{neighbour.Id}", admin, _ct, new
        {
            name = "Quillacollo",
            geometry = FareTestData.PolygonBody(FareTestData.Square(Longitude, Latitude, 1000, eastM: 200)),
        });

        var problem = await overlapping.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct);
        Assert.Equal("business-rule", problem.GetProperty("type").GetString());
        Assert.Contains("«Cercado»", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, movedOnto.StatusCode);
    }

    [Fact]
    public async Task Zones_OnlyTenantAdmins_AndAnotherCentralGets404()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var otherAdmin = await SignInAdminAsync(api, client);
        var operatorUser = await api.SignInAsAsync(client, admin.User.TenantId, "TenantOperator", _ct);
        var geometry = FareTestData.PolygonBody(FareTestData.Square(Longitude, Latitude, 1000));
        using var created = await client.PostAsAsync("/admin/zones", admin, _ct, new { name = "Propia", geometry });
        var zone = await created.ExpectAsync<ZoneResponse>(HttpStatusCode.Created, _ct);

        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Get, $"/admin/zones/{zone.Id}", null),
                     (HttpMethod.Put, $"/admin/zones/{zone.Id}", new { name = "Ajena", geometry, version = zone.Version }),
                     (HttpMethod.Post, $"/admin/zones/{zone.Id}/archive", new { }),
                 })
        {
            using var foreign = await client.SendAsAsync(method, path, otherAdmin.Cookies, _ct, body);
            Assert.True(foreign.StatusCode == HttpStatusCode.NotFound, $"{method} {path} respondió {(int)foreign.StatusCode}.");
        }

        using var foreignList = await client.GetAsAsync("/admin/zones", otherAdmin, _ct);
        using var foreignCreate = await client.PostAsAsync("/admin/zones", otherAdmin, _ct, new { name = "Propia", geometry });
        using var operatorList = await client.GetAsAsync("/admin/zones", operatorUser, _ct);
        using var operatorCreate = await client.PostAsAsync("/admin/zones", operatorUser, _ct, new { name = "Otra", geometry });

        Assert.Equal(0, (await foreignList.ExpectAsync<PagedResult<ZoneResponse>>(HttpStatusCode.OK, _ct)).Total);
        Assert.Equal(HttpStatusCode.Created, foreignCreate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, operatorList.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, operatorCreate.StatusCode);
    }

    [Fact]
    public async Task Zones_UsedByADraftOrAnInForceFare_CannotBeArchived_ButOnlySupersededUseAllowsIt()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var lineId = await CreateLineAsync(client, admin);
        var line = new TestLine(admin.User.TenantId!.Value, lineId);
        var oldZone = await CreateZoneAsync(client, admin, "Antigua", 0);
        var newZone = await CreateZoneAsync(client, admin, "Nueva", 2000);
        var draftZone = await CreateZoneAsync(client, admin, "En borrador", 4000);
        await database.InsertFareTableAsync(line, "Published", 1, DateTimeOffset.UtcNow.AddDays(-5), _ct, FareTestData.FullSegment(oldZone, oldZone, 300));
        var current = await database.InsertFareTableAsync(line, "Published", 2, DateTimeOffset.UtcNow.AddDays(-1), _ct, FareTestData.FullSegment(newZone, newZone, 350));
        await database.InsertFareTableAsync(line, "Draft", 3, null, _ct, new TestFareRule(draftZone, draftZone, "General", 400));

        using var inForce = await client.PostAsAsync($"/admin/zones/{newZone}/archive", admin, _ct);
        using var inDraft = await client.PostAsAsync($"/admin/zones/{draftZone}/archive", admin, _ct);
        using var superseded = await client.PostAsAsync($"/admin/zones/{oldZone}/archive", admin, _ct);

        Assert.Contains("vigente o programada", (await inForce.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Contains("borrador", (await inDraft.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(ZoneStatus.Archived, (await superseded.ExpectAsync<ZoneResponse>(HttpStatusCode.OK, _ct)).Status);
        using var stillShown = await client.GetAsAsync($"/admin/fares/{current}", admin, _ct);
        Assert.Equal(HttpStatusCode.OK, stillShown.StatusCode);
    }

    [Fact]
    public async Task HugeZoneBodies_AreRejectedWith413()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var json = new StringBuilder("""{"name":"Grande","geometry":{"type":"Polygon","coordinates":[[""");
        for (var index = 0; index < 60_000; index++)
        {
            json.Append(index == 0 ? string.Empty : ",").Append("[-66.1612345678901,-17.4012345678901]");
        }

        json.Append("]]}}");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/admin/zones");
        request.Content = new StringContent(json.ToString(), Encoding.UTF8, "application/json");
        request.Headers.Add("Origin", IdentityApiFactory.PanelOrigin);
        admin.Cookies.Apply(request);

        using var response = await client.SendAsync(request, _ct);

        Assert.True(json.Length > ZoneEndpoints.MaxBodyBytes);
        Assert.Equal("payload-too-large", (await response.ExpectProblemAsync(HttpStatusCode.RequestEntityTooLarge, _ct)).GetProperty("type").GetString());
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
        using var response = await client.PostAsAsync("/admin/lines", admin, _ct, new { code = "Z" + TestData.Unique(4), name = "Línea de zonas", color = "#123456" });
        return (await response.ExpectAsync<LineResponse>(HttpStatusCode.Created, _ct)).Id;
    }
}
