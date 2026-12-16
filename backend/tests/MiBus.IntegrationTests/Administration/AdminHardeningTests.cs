using System.Net;
using MiBus.Application.Fleet;
using MiBus.Application.Organization;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

public sealed class AdminHardeningTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task UpdatingAnOwnBus_WithALineOrOwnerOfAnotherTenant_Is400()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var mine = await database.SeedTenantAsync(_ct);
        var other = await database.SeedTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, mine.TenantId, "TenantAdmin", _ct);
        var plate = await database.AdminScalarAsync<string>("SELECT plate FROM buses WHERE id = @id", mine.BusId, _ct);

        using var foreignLine = await client.PutLatestAsAsync($"/admin/buses/{mine.BusId}", admin, _ct, Bus(other.LineId, plate!, ownerId: mine.OwnerId));
        using var foreignOwner = await client.PutLatestAsAsync($"/admin/buses/{mine.BusId}", admin, _ct, Bus(mine.LineId, plate!, ownerId: other.OwnerId));

        var lineProblem = await foreignLine.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        var ownerProblem = await foreignOwner.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        Assert.Equal("La línea seleccionada no existe.", lineProblem.GetProperty("errors").GetProperty("lineId")[0].GetString());
        Assert.Equal("El propietario seleccionado no existe.", ownerProblem.GetProperty("errors").GetProperty("ownerId")[0].GetString());
        Assert.Equal(mine.LineId, await database.AdminScalarAsync<Guid>("SELECT line_id FROM buses WHERE id = @id", mine.BusId, _ct));
        Assert.Equal(mine.OwnerId, await database.AdminScalarAsync<Guid>("SELECT owner_id FROM buses WHERE id = @id", mine.BusId, _ct));
    }

    [Fact]
    public async Task InactiveLines_DoNotAcceptBuses_ButTheirBusesCanStillBeEdited()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        using var activeLine = await client.PostAsAsync("/admin/lines", admin, _ct, new { code = "1", name = "Activa", color = "#000000" });
        using var otherLine = await client.PostAsAsync("/admin/lines", admin, _ct, new { code = "2", name = "Se desactiva", color = "#000000" });
        var active = (await activeLine.ExpectAsync<LineResponse>(HttpStatusCode.Created, _ct)).Id;
        var closing = (await otherLine.ExpectAsync<LineResponse>(HttpStatusCode.Created, _ct)).Id;
        var plate = "I" + TestData.Unique(6);
        var movingPlate = "J" + TestData.Unique(6);
        using var busOnClosing = await client.PostAsAsync("/admin/buses", admin, _ct, Bus(closing, plate));
        using var busOnActive = await client.PostAsAsync("/admin/buses", admin, _ct, Bus(active, movingPlate));
        var existing = await busOnClosing.ExpectAsync<BusResponse>(HttpStatusCode.Created, _ct);
        var moving = await busOnActive.ExpectAsync<BusResponse>(HttpStatusCode.Created, _ct);
        using var deactivate = await client.PutLatestAsAsync($"/admin/lines/{closing}", admin, _ct, new { code = "2", name = "Se desactiva", color = "#000000", active = false });
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);

        using var create = await client.PostAsAsync("/admin/buses", admin, _ct, Bus(closing, "K" + TestData.Unique(6), "9"));
        using var move = await client.PutLatestAsAsync($"/admin/buses/{moving.Id}", admin, _ct, Bus(closing, movingPlate, "8"));
        using var keep = await client.PutLatestAsAsync($"/admin/buses/{existing.Id}", admin, _ct, Bus(closing, plate, status: "Workshop"));

        Assert.Equal("La línea seleccionada está inactiva.", (await create.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").GetProperty("lineId")[0].GetString());
        Assert.Equal(HttpStatusCode.BadRequest, move.StatusCode);
        Assert.Equal(HttpStatusCode.OK, keep.StatusCode);
    }

    [Fact]
    public async Task HugePageNumbers_Are400()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var admin = await api.SignInAsAsync(client, (await database.CreateTenantAsync(_ct)).Id, "TenantAdmin", _ct);

        using var response = await client.GetAsAsync($"/admin/drivers?page={int.MaxValue}&pageSize=100", admin, _ct);

        Assert.True((await response.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("page", out _));
    }

    [Fact]
    public async Task UsersCannotBeCreatedOrPromotedAsPlatformAdmin()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var target = await api.CreateUserAsync(tenant.Id, _ct, "TenantOperator");
        var email = $"root{TestData.Unique().ToLowerInvariant()}@test.bo";

        using var create = await client.PostAsAsync("/admin/users", admin, _ct, new { email, fullName = "Raíz", role = "PlatformAdmin" });
        using var promote = await client.PutLatestAsAsync($"/admin/users/{target.Id}", admin, _ct, new { fullName = "Raíz", role = "PlatformAdmin", status = "Active" });

        Assert.True((await create.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("role", out _));
        Assert.True((await promote.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).GetProperty("errors").TryGetProperty("role", out _));
        Assert.Equal("TenantOperator", await database.AdminScalarAsync<string>("SELECT role FROM users WHERE id = @id", target.Id, _ct));
    }

    [Fact]
    public async Task Audit_RecordsUpdatesOnlyWhenSomethingChanged()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var user = await api.CreateUserAsync(tenant.Id, _ct, "TenantOperator");
        var ci = "7" + TestData.Unique(6);
        using var createdDriver = await client.PostAsAsync("/admin/drivers", admin, _ct, Driver(ci, "Carlos  Mamani", "Active"));
        var driver = (await createdDriver.ExpectAsync<CreateDriverResponse>(HttpStatusCode.Created, _ct)).Driver;

        using var sameDriver = await client.PutLatestAsAsync($"/admin/drivers/{driver.Id}", admin, _ct, Driver(ci.Insert(2, " "), " Carlos Mamani ", "Active"));
        using var suspendOnly = await client.PutLatestAsAsync($"/admin/drivers/{driver.Id}", admin, _ct, Driver(ci, "Carlos Mamani", "Suspended"));
        using var renameDriver = await client.PutLatestAsAsync($"/admin/drivers/{driver.Id}", admin, _ct, Driver(ci, "Carlos Mamani Quispe", "Suspended"));
        using var sameUser = await client.PutLatestAsAsync($"/admin/users/{user.Id}", admin, _ct, new { fullName = " Usuaria  de Prueba ", role = "TenantOperator", status = "Active" });
        using var disableOnly = await client.PutLatestAsAsync($"/admin/users/{user.Id}", admin, _ct, new { fullName = "Usuaria de Prueba", role = "TenantOperator", status = "Disabled" });

        Assert.All([sameDriver, suspendOnly, renameDriver, sameUser, disableOnly], response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(
            new[] { "driver.created", "driver.suspended", "driver.updated" },
            (await database.AuditAsync(driver.Id, _ct)).Select(row => row.Action).Order(StringComparer.Ordinal));
        Assert.Equal(["user.disabled"], (await database.AuditAsync(user.Id, _ct)).Select(row => row.Action));
    }

    private static object Bus(Guid lineId, string plate, string internalNumber = "7", Guid? ownerId = null, string status = "Active") =>
        new { lineId, ownerId, plate, internalNumber, vehicleType = "Micro", capacity = 30, status };

    private static object Driver(string ci, string fullName, string status) => new
    {
        fullName,
        ci,
        phone = "70000004",
        licenseNumber = "LIC-1",
        licenseCategory = "C",
        licenseExpiresOn = "2030-01-01",
        status,
    };
}
