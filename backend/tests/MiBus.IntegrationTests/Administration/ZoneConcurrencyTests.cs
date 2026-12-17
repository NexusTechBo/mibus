using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using MiBus.Application.Common;
using MiBus.Application.Zones;
using MiBus.Domain.Zones;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Npgsql;

namespace MiBus.IntegrationTests.Administration;

public sealed class ZoneConcurrencyTests(PostgresFixture database)
{
    private const double Longitude = -66.20;
    private const double Latitude = -17.50;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListAndDetail_IncludeTheVersion()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var created = await CreateZoneAsync(client, admin, "Cercado", 0);

        using var list = await client.GetAsAsync("/admin/zones", admin, _ct);
        var listed = Assert.Single((await list.ExpectAsync<PagedResult<ZoneResponse>>(HttpStatusCode.OK, _ct)).Items);
        var detail = await DetailAsync(client, admin, created.Id);

        Assert.NotEqual(0u, created.Version);
        Assert.Equal(created.Version, listed.Version);
        Assert.Equal(created.Version, detail.Version);
    }

    [Fact]
    public async Task Update_RequiresTheCurrentVersion_AndReturnsTheNewOne()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var zone = await CreateZoneAsync(client, admin, "Cercado", 0);
        var path = $"/admin/zones/{zone.Id}";

        using var withoutVersion = await client.PutAsAsync(path, admin, _ct, Body("Sin versión", 0, version: null));
        using var zeroVersion = await client.PutAsAsync(path, admin, _ct, Body("Versión cero", 0, version: 0));
        Assert.Equal(HttpStatusCode.BadRequest, withoutVersion.StatusCode);
        await AssertVersionRequiredAsync(zeroVersion);

        using var first = await client.PutAsAsync(path, admin, _ct, Body("Centro", 0, zone.Version));
        var saved = await first.ExpectAsync<ZoneResponse>(HttpStatusCode.OK, _ct);
        using var stale = await client.PutAsAsync(path, admin, _ct, Body("Pisada", 200, zone.Version));
        await AssertConcurrencyConflictAsync(stale);

        var current = await DetailAsync(client, admin, zone.Id);
        Assert.Equal("Centro", saved.Name);
        Assert.NotEqual(zone.Version, saved.Version);
        Assert.Equal(saved.Version, current.Version);
        Assert.Equal("Centro", current.Name);
        Assert.Equal(saved.Geometry.Coordinates[0], current.Geometry.Coordinates[0]);
        Assert.Equal(1L, await database.CountAuditAsync("zone.updated", zone.Id, _ct));
    }

    [Fact]
    public async Task Update_TwoEditsWithTheSameVersionAtOnce_OnlyOneWins()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var zone = await CreateZoneAsync(client, admin, "Cercado", 0);
        var path = $"/admin/zones/{zone.Id}";

        var responses = await Task.WhenAll(
            client.PutAsAsync(path, admin, _ct, Body("Norte", 0, zone.Version)),
            client.PutAsAsync(path, admin, _ct, Body("Sur", 100, zone.Version)));

        try
        {
            var winner = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            await AssertConcurrencyConflictAsync(Assert.Single(responses, r => r.StatusCode != HttpStatusCode.OK));
            var saved = await winner.ExpectAsync<ZoneResponse>(HttpStatusCode.OK, _ct);
            var current = await DetailAsync(client, admin, zone.Id);
            Assert.Equal((saved.Name, saved.Version), (current.Name, current.Version));
            Assert.Equal(saved.Geometry.Coordinates[0], current.Geometry.Coordinates[0]);
            Assert.Equal(1L, await database.CountAuditAsync("zone.updated", zone.Id, _ct));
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
    public async Task CreateAndArchive_DoNotAskForAVersion()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var zone = await CreateZoneAsync(client, admin, "Cercado", 0);
        using var edited = await client.PutAsAsync($"/admin/zones/{zone.Id}", admin, _ct, Body("Centro", 0, zone.Version));
        var saved = await edited.ExpectAsync<ZoneResponse>(HttpStatusCode.OK, _ct);

        using var archived = await client.PostAsAsync($"/admin/zones/{zone.Id}/archive", admin, _ct);
        var result = await archived.ExpectAsync<ZoneResponse>(HttpStatusCode.OK, _ct);
        using var editArchived = await client.PutAsAsync($"/admin/zones/{zone.Id}", admin, _ct, Body("Otra", 0, result.Version));

        Assert.Equal(ZoneStatus.Archived, result.Status);
        Assert.NotEqual(saved.Version, result.Version);
        Assert.Equal(result.Version, (await DetailAsync(client, admin, zone.Id)).Version);
        Assert.Equal("conflict", (await editArchived.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("type").GetString());
    }

    [Fact]
    public async Task Update_OverlappingAnotherZone_IsStill422_AndChangesNothing()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var cercado = await CreateZoneAsync(client, admin, "Cercado", 0);
        var neighbour = await CreateZoneAsync(client, admin, "Quillacollo", 1000);

        using var movedOnto = await client.PutAsAsync($"/admin/zones/{neighbour.Id}", admin, _ct, Body("Quillacollo", 200, neighbour.Version));

        var problem = await movedOnto.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct);
        Assert.Equal("business-rule", problem.GetProperty("type").GetString());
        Assert.Contains("«Cercado»", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(cercado.Id.ToString(), problem.GetProperty("zoneId").GetString());
        var current = await DetailAsync(client, admin, neighbour.Id);
        Assert.Equal(neighbour.Version, current.Version);
        Assert.Equal(neighbour.Geometry.Coordinates[0], current.Geometry.Coordinates[0]);
        Assert.Equal(0L, await database.CountAuditAsync("zone.updated", neighbour.Id, _ct));
    }

    [Fact]
    public async Task Overlap_IdentifiesTheOtherZoneById_EvenWhenItsNameHasGuillemets()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var tricky = await CreateZoneAsync(client, admin, "Cercado » Norte «bis»", 0);

        using var overlapping = await client.PostAsAsync("/admin/zones", admin, _ct, Body("Encimada", 600, version: null));

        var problem = await overlapping.ExpectProblemAsync(HttpStatusCode.UnprocessableEntity, _ct);
        Assert.Equal("business-rule", problem.GetProperty("type").GetString());
        Assert.Contains("«Cercado » Norte «bis»»", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(tricky.Id.ToString(), problem.GetProperty("zoneId").GetString());
    }

    [Fact]
    public async Task Update_WaitingForARowChangedByAnotherTransaction_IsAConcurrencyConflict_NotAnOverlap()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        await CreateZoneAsync(client, admin, "Cercado", 0);
        var neighbour = await CreateZoneAsync(client, admin, "Quillacollo", 1000);

        await using var holder = await database.Admin.OpenConnectionAsync(_ct);
        await using var transaction = await holder.BeginTransactionAsync(_ct);
        await ExecuteAsync(holder, "SELECT 1 FROM zones WHERE id = @id FOR UPDATE", neighbour.Id);
        await ExecuteAsync(holder, "UPDATE zones SET updated_at = updated_at WHERE id = @id", neighbour.Id);

        var pending = client.PutAsAsync($"/admin/zones/{neighbour.Id}", admin, _ct, Body("Quillacollo", 200, neighbour.Version));
        try
        {
            await WaitUntilBlockedOnAsync(holder, pending);
            Assert.False(pending.IsCompleted);
            await transaction.CommitAsync(_ct);

            using var response = await pending;
            await AssertConcurrencyConflictAsync(response);
        }
        finally
        {
            if (!pending.IsCompleted)
            {
                await transaction.RollbackAsync(_ct);
            }
        }

        var current = await DetailAsync(client, admin, neighbour.Id);
        Assert.NotEqual(neighbour.Version, current.Version);
        Assert.Equal(neighbour.Geometry.Coordinates[0], current.Geometry.Coordinates[0]);
        Assert.Equal(0L, await database.CountAuditAsync("zone.updated", neighbour.Id, _ct));
    }

    private async Task WaitUntilBlockedOnAsync(NpgsqlConnection holder, Task<HttpResponseMessage> pending)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        while (DateTimeOffset.UtcNow < deadline)
        {
            Assert.False(pending.IsCompleted, "El PUT terminó sin esperar el bloqueo de la fila.");
            await using var command = new NpgsqlCommand(
                """
                SELECT count(*) FROM pg_locks
                WHERE NOT granted AND locktype = 'transactionid' AND transactionid = pg_current_xact_id()::xid
                """,
                holder);
            if ((long)(await command.ExecuteScalarAsync(_ct))! > 0)
            {
                return;
            }

            await Task.Delay(50, _ct);
        }

        Assert.Fail("El PUT no llegó a esperar el bloqueo de la fila de la zona.");
    }

    private async Task ExecuteAsync(NpgsqlConnection connection, string sql, Guid id)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync(_ct);
    }

    private static JsonObject Body(string name, double eastM, uint? version)
    {
        var body = new JsonObject
        {
            ["name"] = name,
            ["geometry"] = JsonNodeOf(FareTestData.PolygonBody(FareTestData.Square(Longitude, Latitude, 1000, eastM: eastM))),
        };
        if (version is { } value)
        {
            body["version"] = value;
        }

        return body;
    }

    private static JsonNode JsonNodeOf(object value) => JsonSerializer.SerializeToNode(value, value.GetType())!;

    private async Task<ZoneResponse> CreateZoneAsync(HttpClient client, SignedInUser admin, string name, double eastM)
    {
        using var response = await client.PostAsAsync("/admin/zones", admin, _ct, Body(name, eastM, version: null));
        return await response.ExpectAsync<ZoneResponse>(HttpStatusCode.Created, _ct);
    }

    private async Task<ZoneResponse> DetailAsync(HttpClient client, SignedInUser admin, Guid id)
    {
        using var response = await client.GetAsAsync($"/admin/zones/{id}", admin, _ct);
        return await response.ExpectAsync<ZoneResponse>(HttpStatusCode.OK, _ct);
    }

    private async Task<SignedInUser> SignInAdminAsync(IdentityApiFactory api, HttpClient client)
    {
        var tenant = await database.CreateTenantAsync(_ct);
        return await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
    }

    private async Task AssertVersionRequiredAsync(HttpResponseMessage response)
    {
        var problem = await response.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("version", out _), problem.ToString());
    }

    private async Task AssertConcurrencyConflictAsync(HttpResponseMessage response)
    {
        var problem = await response.ExpectProblemAsync(HttpStatusCode.Conflict, _ct);
        Assert.Equal("concurrency-conflict", problem.GetProperty("type").GetString());
        Assert.Equal("Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.", problem.GetProperty("detail").GetString());
    }
}
