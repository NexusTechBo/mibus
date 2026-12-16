using System.Net;
using MiBus.Application.Common;
using MiBus.Application.Fleet;
using MiBus.Application.Organization;
using MiBus.Domain.Fleet;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

public sealed class FleetAdministrationTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lines_CreateUpdateFilter_AndDuplicateCodeIsA409()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);

        using var created = await client.PostAsAsync("/admin/lines", admin, _ct, new { code = " 7-a ", name = "Cala  Cala", color = "0e6b55" });
        var line = await created.ExpectAsync<LineResponse>(HttpStatusCode.Created, _ct);
        using var duplicate = await client.PostAsAsync("/admin/lines", admin, _ct, new { code = "7a", name = "Otra", color = "#000000" });
        using var updated = await client.PutLatestAsAsync($"/admin/lines/{line.Id}", admin, _ct, new { code = "7A", name = "Cala Cala – Centro", color = "#0E6B55", active = false });
        using var inactive = await client.GetAsAsync("/admin/lines?active=false&q=centro", admin, _ct);

        Assert.Equal($"/admin/lines/{line.Id}", created.Headers.Location?.OriginalString);
        Assert.Equal(("7A", "Cala Cala", "#0E6B55", true), (line.Code, line.Name, line.Color, line.Active));
        await duplicate.ExpectDuplicateAsync("code", "Ya existe una línea con ese código.", _ct);
        Assert.False((await updated.ExpectAsync<LineResponse>(HttpStatusCode.OK, _ct)).Active);
        Assert.Equal(line.Id, Assert.Single((await inactive.ExpectAsync<PagedResult<LineResponse>>(HttpStatusCode.OK, _ct)).Items).Id);
    }

    [Fact]
    public async Task Buses_DuplicatePlateAndInternalNumber_Return409WithMessages()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var line105 = await CreateLineAsync(client, admin, "105");
        var line110 = await CreateLineAsync(client, admin, "110");
        var plate = "B" + TestData.Unique(6);

        var bus = await CreateBusAsync(client, admin, line105, plate, "12");
        using var samePlate = await client.PostAsAsync("/admin/buses", admin, _ct, Bus(line110, plate.ToLowerInvariant().Insert(3, "-"), "50"));
        using var sameNumber = await client.PostAsAsync("/admin/buses", admin, _ct, Bus(line105, "C" + TestData.Unique(6), " 12 "));
        using var otherLine = await client.PostAsAsync("/admin/buses", admin, _ct, Bus(line110, "D" + TestData.Unique(6), "12"));

        Assert.Equal(plate, bus.Plate);
        await samePlate.ExpectDuplicateAsync("plate", "Esta placa ya está registrada.", _ct);
        await sameNumber.ExpectDuplicateAsync("internalNumber", "Ya existe un bus con ese número interno en la línea.", _ct);
        Assert.Equal(HttpStatusCode.Created, otherLine.StatusCode);
    }

    [Fact]
    public async Task Buses_PlateIsUniqueAcrossTenants()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var other = await database.SeedTenantAsync(_ct);
        var otherPlate = await database.AdminScalarAsync<string>("SELECT plate FROM buses WHERE id = @id", other.BusId, _ct);
        var admin = await SignInAdminAsync(api, client);
        var line = await CreateLineAsync(client, admin, "105");

        using var response = await client.PostAsAsync("/admin/buses", admin, _ct, Bus(line, otherPlate!, "1"));

        await response.ExpectDuplicateAsync("plate", "Esta placa ya está registrada.", _ct);
    }

    [Fact]
    public async Task Buses_UpdateWithAStaleVersion_Is409AndChangesNothing()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var line = await CreateLineAsync(client, admin, "105");
        var plate = "V" + TestData.Unique(6);
        var loaded = await CreateBusAsync(client, admin, line, plate, "12");

        using var workshop = await client.PutAsAsync($"/admin/buses/{loaded.Id}", admin, _ct, Versioned(Bus(line, plate, "12", "Workshop"), loaded.Version));
        var inWorkshop = await workshop.ExpectAsync<BusResponse>(HttpStatusCode.OK, _ct);
        using var stale = await client.PutAsAsync($"/admin/buses/{loaded.Id}", admin, _ct, Versioned(Bus(line, plate, "12", "Active", capacity: 40), loaded.Version));
        using var missing = await client.PutAsAsync($"/admin/buses/{loaded.Id}", admin, _ct, Bus(line, plate, "12", "Active"));
        using var current = await client.GetAsAsync($"/admin/buses/{loaded.Id}", admin, _ct);
        var after = await current.ExpectAsync<BusResponse>(HttpStatusCode.OK, _ct);

        Assert.NotEqual(loaded.Version, inWorkshop.Version);
        await AssertConcurrencyConflictAsync(stale);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal((BusStatus.Workshop, 30, inWorkshop.Version), (after.Status, after.Capacity, after.Version));
    }

    [Fact]
    public async Task Drivers_EditingWithAStaleVersion_DoesNotUndoASuspension()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var created = await CreateDriverAsync(client, admin, DateTime.UtcNow.AddYears(2));
        var loaded = created.Driver;
        var ci = loaded.Ci;

        using var suspend = await client.PutAsAsync(
            $"/admin/drivers/{loaded.Id}", admin, _ct, Versioned(DriverUpdate(ci, loaded.Phone, "Suspended", loaded.LicenseExpiresOn), loaded.Version));
        var suspended = await suspend.ExpectAsync<DriverDetailResponse>(HttpStatusCode.OK, _ct);
        using var stale = await client.PutAsAsync(
            $"/admin/drivers/{loaded.Id}", admin, _ct, Versioned(DriverUpdate(ci, "79999999", "Active", loaded.LicenseExpiresOn), loaded.Version));
        using var current = await client.GetAsAsync($"/admin/drivers/{loaded.Id}", admin, _ct);
        var after = await current.ExpectAsync<DriverDetailResponse>(HttpStatusCode.OK, _ct);
        using var list = await client.GetAsAsync($"/admin/drivers?q={ci}", admin, _ct);
        var listed = Assert.Single((await list.ExpectAsync<PagedResult<DriverResponse>>(HttpStatusCode.OK, _ct)).Items);

        Assert.NotEqual(loaded.Version, suspended.Version);
        await AssertConcurrencyConflictAsync(stale);
        Assert.Equal((DriverStatus.Suspended, loaded.Phone, suspended.Version), (after.Status, after.Phone, after.Version));
        Assert.Equal(suspended.Version, listed.Version);
        Assert.DoesNotContain(await database.AuditAsync(loaded.Id, _ct), row => row.Action == "driver.reactivated");
    }

    [Fact]
    public async Task Owners_UpdateWithAStaleVersion_Is409AndChangesNothing()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        using var create = await client.PostAsAsync("/admin/owners", admin, _ct, new { fullName = "Juan Pérez" });
        var loaded = await create.ExpectAsync<OwnerDetailResponse>(HttpStatusCode.Created, _ct);

        using var renamed = await client.PutAsAsync($"/admin/owners/{loaded.Id}", admin, _ct, new { fullName = "Juan Pérez Rojas", version = loaded.Version });
        var updated = await renamed.ExpectAsync<OwnerDetailResponse>(HttpStatusCode.OK, _ct);
        using var stale = await client.PutAsAsync($"/admin/owners/{loaded.Id}", admin, _ct, new { fullName = "Otro nombre", version = loaded.Version });
        using var current = await client.GetAsAsync($"/admin/owners/{loaded.Id}", admin, _ct);
        var after = await current.ExpectAsync<OwnerDetailResponse>(HttpStatusCode.OK, _ct);

        Assert.NotEqual(loaded.Version, updated.Version);
        await AssertConcurrencyConflictAsync(stale);
        Assert.Equal(("Juan Pérez Rojas", updated.Version), (after.FullName, after.Version));
    }

    [Fact]
    public async Task Buses_RetiringIsFinal_FreesThePlate_AndIsAudited()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var line = await CreateLineAsync(client, admin, "105");
        var plate = "R" + TestData.Unique(6);
        var bus = await CreateBusAsync(client, admin, line, plate, "12");

        using var workshop = await client.PutLatestAsAsync($"/admin/buses/{bus.Id}", admin, _ct, Bus(line, plate, "12", "Workshop", capacity: 25));
        using var retired = await client.PutLatestAsAsync($"/admin/buses/{bus.Id}", admin, _ct, Bus(line, plate, "12", "Retired", capacity: 25));
        using var afterRetire = await client.PutLatestAsAsync($"/admin/buses/{bus.Id}", admin, _ct, Bus(line, plate, "12", "Active"));
        using var reused = await client.PostAsAsync("/admin/buses", admin, _ct, Bus(line, plate, "12"));

        Assert.Equal(BusStatus.Workshop, (await workshop.ExpectAsync<BusResponse>(HttpStatusCode.OK, _ct)).Status);
        Assert.Equal(BusStatus.Retired, (await retired.ExpectAsync<BusResponse>(HttpStatusCode.OK, _ct)).Status);
        var problem = await afterRetire.ExpectProblemAsync(HttpStatusCode.Conflict, _ct);
        Assert.Equal("El bus está dado de baja y no se puede modificar.", problem.GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.Created, reused.StatusCode);

        var audit = await database.AuditAsync(bus.Id, _ct);
        Assert.Equal(new[] { "bus.created", "bus.retired", "bus.updated" }, audit.Select(row => row.Action).Order(StringComparer.Ordinal));
        Assert.Contains("\"status\": \"Retired\"", audit.Single(row => row.Action == "bus.retired").Data, StringComparison.Ordinal);
        Assert.Equal(admin.User.Id, await database.AdminScalarAsync<Guid>(
            "SELECT actor_id FROM audit_logs WHERE entity_id = @id AND action = 'bus.retired'", bus.Id, _ct));
    }

    [Fact]
    public async Task Buses_UnknownLineOrOwner_AreValidationErrors()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var line = await CreateLineAsync(client, admin, "105");
        var foreign = await database.SeedTenantAsync(_ct);

        using var unknownLine = await client.PostAsAsync("/admin/buses", admin, _ct, Bus(foreign.LineId, "U" + TestData.Unique(6), "1"));
        using var unknownOwner = await client.PostAsAsync(
            "/admin/buses",
            admin,
            _ct,
            new { lineId = line, ownerId = foreign.OwnerId, plate = "V" + TestData.Unique(6), internalNumber = "1", vehicleType = "Micro", capacity = 30, status = "Active" });
        using var retiredOnCreate = await client.PostAsAsync("/admin/buses", admin, _ct, Bus(line, "W" + TestData.Unique(6), "2", "Retired"));

        var lineProblem = await unknownLine.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        var ownerProblem = await unknownOwner.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        var statusProblem = await retiredOnCreate.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        Assert.Equal("La línea seleccionada no existe.", lineProblem.GetProperty("errors").GetProperty("lineId")[0].GetString());
        Assert.Equal("El propietario seleccionado no existe.", ownerProblem.GetProperty("errors").GetProperty("ownerId")[0].GetString());
        Assert.True(statusProblem.GetProperty("errors").TryGetProperty("status", out _));
    }

    [Fact]
    public async Task Owners_DuplicateCi_DeleteWithBuses_AndDetailWithBuses()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var line = await CreateLineAsync(client, admin, "105");
        var ci = "4" + TestData.Unique(6);

        using var createdOwner = await client.PostAsAsync("/admin/owners", admin, _ct, new { fullName = "Juan Pérez", ci, phone = "70711111" });
        var owner = await createdOwner.ExpectAsync<OwnerDetailResponse>(HttpStatusCode.Created, _ct);
        using var duplicate = await client.PostAsAsync("/admin/owners", admin, _ct, new { fullName = "Otro", ci = ci.Insert(2, " ") });
        using var lonely = await client.PostAsAsync("/admin/owners", admin, _ct, new { fullName = "Sin buses" });
        var lonelyOwner = await lonely.ExpectAsync<OwnerDetailResponse>(HttpStatusCode.Created, _ct);
        using var bus = await client.PostAsAsync(
            "/admin/buses",
            admin,
            _ct,
            new { lineId = line, ownerId = owner.Id, plate = "O" + TestData.Unique(6), internalNumber = "5", vehicleType = "Minibus", capacity = 18, status = "Active" });
        using var detail = await client.GetAsAsync($"/admin/owners/{owner.Id}", admin, _ct);
        using var list = await client.GetAsAsync($"/admin/owners?q={ci}", admin, _ct);
        using var deleteWithBuses = await client.DeleteAsAsync($"/admin/owners/{owner.Id}", admin, _ct);
        using var deleteLonely = await client.DeleteAsAsync($"/admin/owners/{lonelyOwner.Id}", admin, _ct);
        using var deletedAgain = await client.DeleteAsAsync($"/admin/owners/{lonelyOwner.Id}", admin, _ct);

        await duplicate.ExpectDuplicateAsync("ci", "Ese CI ya está registrado en la central.", _ct);
        var busResponse = await bus.ExpectAsync<BusResponse>(HttpStatusCode.Created, _ct);
        Assert.Equal("Juan Pérez", busResponse.OwnerName);
        Assert.Equal(busResponse.Id, Assert.Single((await detail.ExpectAsync<OwnerDetailResponse>(HttpStatusCode.OK, _ct)).Buses).Id);
        Assert.Equal(1, Assert.Single((await list.ExpectAsync<PagedResult<OwnerResponse>>(HttpStatusCode.OK, _ct)).Items).BusCount);
        Assert.Equal(HttpStatusCode.Conflict, deleteWithBuses.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleteLonely.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
    }

    [Fact]
    public async Task Drivers_CreateReturnsAWorkingPin_DuplicateCiIs409_AndAuditHasNoSecrets()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var ci = "7" + TestData.Unique(6);
        var deviceId = "android-" + TestData.Unique();

        using var response = await client.PostAsAsync("/admin/drivers", admin, _ct, Driver(ci));
        var created = await response.ExpectAsync<CreateDriverResponse>(HttpStatusCode.Created, _ct);
        using var duplicate = await client.PostAsAsync("/admin/drivers", admin, _ct, Driver(ci.ToLowerInvariant().Insert(1, "-")));
        var session = await client.DriverLoginAsync(ci, created.Pin, deviceId, _ct);
        using var detail = await client.GetAsAsync($"/admin/drivers/{created.Driver.Id}", admin, _ct);

        Assert.Matches("^[0-9]{6}$", created.Pin);
        Assert.Equal($"/admin/drivers/{created.Driver.Id}", response.Headers.Location?.OriginalString);
        Assert.Null(created.Driver.Device);
        await duplicate.ExpectDuplicateAsync("ci", "Ese CI ya está registrado en la central.", _ct);
        Assert.Equal(created.Driver.Id, session.Driver.Id);
        Assert.Equal("Moto G", (await detail.ExpectAsync<DriverDetailResponse>(HttpStatusCode.OK, _ct)).Device?.Model);
        var pinHash = await database.AdminScalarAsync<string>("SELECT pin_hash FROM drivers WHERE id = @id", created.Driver.Id, _ct);
        Assert.NotEqual(created.Pin, pinHash);
        var audit = await database.AuditAsync(created.Driver.Id, _ct);
        Assert.Contains(audit, row => row.Action == "driver.created");
        AdminTestKit.AssertHasNoSecrets(audit, created.Pin, pinHash!);
    }

    [Fact]
    public async Task Lists_ArePaginatedAndFiltered()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await SignInAdminAsync(api, client);
        var line105 = await CreateLineAsync(client, admin, "105");
        var line110 = await CreateLineAsync(client, admin, "110");
        await CreateBusAsync(client, admin, line105, "P" + TestData.Unique(6), "1");
        await CreateBusAsync(client, admin, line105, "P" + TestData.Unique(6), "2", "Workshop");
        var target = await CreateBusAsync(client, admin, line110, "QQ" + TestData.Unique(6), "3");
        var expiring = await CreateDriverAsync(client, admin, DateTime.UtcNow.AddDays(10));
        await CreateDriverAsync(client, admin, DateTime.UtcNow.AddDays(400));

        using var firstPage = await client.GetAsAsync("/admin/buses?page=1&pageSize=2", admin, _ct);
        using var secondPage = await client.GetAsAsync("/admin/buses?page=2&pageSize=2", admin, _ct);
        using var byLine = await client.GetAsAsync($"/admin/buses?lineId={line110}", admin, _ct);
        using var byStatus = await client.GetAsAsync("/admin/buses?status=Workshop", admin, _ct);
        using var bySearch = await client.GetAsAsync($"/admin/buses?q={target.Plate[..4].ToLowerInvariant()}", admin, _ct);
        using var tooBig = await client.GetAsAsync("/admin/buses?pageSize=101", admin, _ct);
        using var licenses = await client.GetAsAsync("/admin/drivers?licenseExpiresWithinDays=30", admin, _ct);

        var first = await firstPage.ExpectAsync<PagedResult<BusResponse>>(HttpStatusCode.OK, _ct);
        var second = await secondPage.ExpectAsync<PagedResult<BusResponse>>(HttpStatusCode.OK, _ct);
        Assert.Equal((3, 1, 2, 2), (first.Total, first.Page, first.PageSize, first.Items.Count));
        Assert.Single(second.Items);
        Assert.Empty(first.Items.Select(b => b.Id).Intersect(second.Items.Select(b => b.Id)));
        Assert.Equal(target.Id, Assert.Single((await byLine.ExpectAsync<PagedResult<BusResponse>>(HttpStatusCode.OK, _ct)).Items).Id);
        Assert.Equal("2", Assert.Single((await byStatus.ExpectAsync<PagedResult<BusResponse>>(HttpStatusCode.OK, _ct)).Items).InternalNumber);
        Assert.Equal(target.Id, Assert.Single((await bySearch.ExpectAsync<PagedResult<BusResponse>>(HttpStatusCode.OK, _ct)).Items).Id);
        var problem = await tooBig.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        Assert.True(problem.GetProperty("errors").TryGetProperty("pageSize", out _));
        Assert.Equal(expiring.Driver.Id, Assert.Single((await licenses.ExpectAsync<PagedResult<DriverResponse>>(HttpStatusCode.OK, _ct)).Items).Id);
    }

    private async Task<SignedInUser> SignInAdminAsync(IdentityApiFactory api, HttpClient client)
    {
        var tenant = await database.CreateTenantAsync(_ct);
        return await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
    }

    private async Task<Guid> CreateLineAsync(HttpClient client, SignedInUser admin, string code)
    {
        using var response = await client.PostAsAsync("/admin/lines", admin, _ct, new { code, name = "Línea " + code, color = "#123456" });
        return (await response.ExpectAsync<LineResponse>(HttpStatusCode.Created, _ct)).Id;
    }

    private async Task<BusResponse> CreateBusAsync(HttpClient client, SignedInUser admin, Guid lineId, string plate, string internalNumber, string status = "Active")
    {
        using var response = await client.PostAsAsync("/admin/buses", admin, _ct, Bus(lineId, plate, internalNumber, status));
        return await response.ExpectAsync<BusResponse>(HttpStatusCode.Created, _ct);
    }

    private async Task<CreateDriverResponse> CreateDriverAsync(HttpClient client, SignedInUser admin, DateTime licenseExpiresOn)
    {
        using var response = await client.PostAsAsync(
            "/admin/drivers",
            admin,
            _ct,
            Driver("7" + TestData.Unique(6), DateOnly.FromDateTime(licenseExpiresOn)));
        return await response.ExpectAsync<CreateDriverResponse>(HttpStatusCode.Created, _ct);
    }

    private static System.Text.Json.Nodes.JsonObject Versioned(object body, uint version)
    {
        var json = System.Text.Json.JsonSerializer.SerializeToNode(body, body.GetType())!.AsObject();
        json["version"] = version;
        return json;
    }

    private static object DriverUpdate(string ci, string phone, string status, DateOnly licenseExpiresOn) => new
    {
        fullName = "Carlos Mamani",
        ci,
        phone,
        licenseNumber = "LIC-" + ci,
        licenseCategory = "C",
        licenseExpiresOn = licenseExpiresOn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        status,
    };

    private async Task AssertConcurrencyConflictAsync(HttpResponseMessage response)
    {
        var problem = await response.ExpectProblemAsync(HttpStatusCode.Conflict, _ct);
        Assert.Equal("concurrency-conflict", problem.GetProperty("type").GetString());
        Assert.Equal("Otro usuario modificó este registro. Vuelva a cargarlo e intente de nuevo.", problem.GetProperty("detail").GetString());
    }

    private static object Bus(Guid lineId, string plate, string internalNumber, string status = "Active", int capacity = 30) =>
        new { lineId, plate, internalNumber, vehicleType = "Micro", capacity, status };

    private static object Driver(string ci, DateOnly? licenseExpiresOn = null) => new
    {
        fullName = "Carlos Mamani",
        ci,
        phone = "70000001",
        licenseNumber = "LIC-" + ci,
        licenseCategory = "C",
        licenseExpiresOn = (licenseExpiresOn ?? new DateOnly(2030, 1, 1)).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
    };
}
