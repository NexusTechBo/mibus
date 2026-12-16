using System.Net;
using MiBus.Application.Common;
using MiBus.Application.Fleet;
using MiBus.Application.Identity.Users;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

public sealed class AdminAuthorizationTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task TenantOperator_CanReadEverySection()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var seeded = await database.SeedTenantAsync(_ct);
        var operatorUser = await api.SignInAsAsync(client, seeded.TenantId, "TenantOperator", _ct);

        foreach (var path in ReadPaths(seeded).Where(path => !path.StartsWith("/admin/users", StringComparison.Ordinal)))
        {
            using var response = await client.GetAsAsync(path, operatorUser, _ct);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET {path} respondió {(int)response.StatusCode}.");
        }
    }

    [Fact]
    public async Task TenantOperator_CannotReadUsers()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var seeded = await database.SeedTenantAsync(_ct);
        var operatorUser = await api.SignInAsAsync(client, seeded.TenantId, "TenantOperator", _ct);

        using var list = await client.GetAsAsync("/admin/users", operatorUser, _ct);
        using var detail = await client.GetAsAsync($"/admin/users/{seeded.UserId}", operatorUser, _ct);
        using var self = await client.GetAsAsync($"/admin/users/{operatorUser.User.Id}", operatorUser, _ct);

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, detail.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, self.StatusCode);
    }

    [Fact]
    public async Task TenantOperator_EveryMutation_Returns403AndChangesNothing()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var seeded = await database.SeedTenantAsync(_ct);
        var operatorUser = await api.SignInAsAsync(client, seeded.TenantId, "TenantOperator", _ct);

        foreach (var (method, path, body) in Mutations(seeded))
        {
            using var response = await client.SendAsAsync(method, path, operatorUser.Cookies, _ct, body);
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {path} respondió {(int)response.StatusCode}.");
        }

        Assert.Equal("stamp", await database.AdminScalarAsync<string>("SELECT security_stamp FROM drivers WHERE id = @id", seeded.DriverId, _ct));
        Assert.Equal("Active", await database.AdminScalarAsync<string>("SELECT status FROM buses WHERE id = @id", seeded.BusId, _ct));
        Assert.Equal(1L, await database.AdminScalarAsync<long>("SELECT count(*) FROM owners WHERE id = @id", seeded.OwnerId, _ct));
    }

    [Fact]
    public async Task ResourcesOfAnotherTenant_Return404ForReadsAndWrites()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var mine = await database.SeedTenantAsync(_ct);
        var other = await database.SeedTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, mine.TenantId, "TenantAdmin", _ct);

        foreach (var path in ReadPaths(other).Where(path => path.Count(c => c == '/') > 2))
        {
            using var response = await client.GetAsAsync(path, admin, _ct);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"GET {path} respondió {(int)response.StatusCode}.");
        }

        foreach (var (method, path, body) in Mutations(other).Where(m => m.Path.Count(c => c == '/') > 2))
        {
            using var response = await client.SendAsAsync(method, path, admin.Cookies, _ct, body);
            Assert.True(response.StatusCode == HttpStatusCode.NotFound, $"{method} {path} respondió {(int)response.StatusCode}.");
        }

        Assert.Equal("stamp", await database.AdminScalarAsync<string>("SELECT security_stamp FROM drivers WHERE id = @id", other.DriverId, _ct));
        Assert.Equal("stamp", await database.AdminScalarAsync<string>("SELECT security_stamp FROM users WHERE id = @id", other.UserId, _ct));
        Assert.Equal(1L, await database.AdminScalarAsync<long>("SELECT count(*) FROM owners WHERE id = @id", other.OwnerId, _ct));
    }

    [Fact]
    public async Task ListsOnlyShowTheOwnTenant()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var mine = await database.SeedTenantAsync(_ct);
        await database.SeedTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, mine.TenantId, "TenantAdmin", _ct);

        using var buses = await client.GetAsAsync("/admin/buses", admin, _ct);
        using var users = await client.GetAsAsync("/admin/users", admin, _ct);
        var busPage = await buses.ExpectAsync<PagedResult<BusResponse>>(HttpStatusCode.OK, _ct);
        var userPage = await users.ExpectAsync<PagedResult<UserResponse>>(HttpStatusCode.OK, _ct);

        Assert.Equal(mine.BusId, Assert.Single(busPage.Items).Id);
        Assert.Equal(new[] { mine.UserId, admin.User.Id }.Order(), userPage.Items.Select(u => u.Id).Order());
    }

    [Fact]
    public async Task PlatformAdmin_CannotUseTenantAdministration_AndTenantAdmin_CannotUsePlatform()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var seeded = await database.SeedTenantAsync(_ct);
        var platformAdmin = await api.SignInAsAsync(client, null, "PlatformAdmin", _ct);
        var tenantAdmin = await api.SignInAsAsync(client, seeded.TenantId, "TenantAdmin", _ct);

        using var adminAsPlatform = await client.GetAsAsync("/admin/buses", platformAdmin, _ct);
        using var platformAsTenant = await client.GetAsAsync("/platform/tenants", tenantAdmin, _ct);
        using var createAsTenant = await client.PostAsAsync(
            "/platform/tenants",
            tenantAdmin,
            _ct,
            new { name = "Intrusa", slug = "intrusa-" + TestData.Unique().ToLowerInvariant(), admin = new { email = "x@y.bo", fullName = "X" } });
        using var anonymous = await client.SendAsAsync(HttpMethod.Get, "/admin/lines", null, _ct);

        Assert.Equal(HttpStatusCode.Forbidden, adminAsPlatform.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, platformAsTenant.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, createAsTenant.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
    }

    private static string[] ReadPaths(SeededTenant seeded) =>
    [
        "/admin/lines",
        "/admin/owners",
        "/admin/buses",
        "/admin/drivers",
        "/admin/users",
        $"/admin/lines/{seeded.LineId}",
        $"/admin/owners/{seeded.OwnerId}",
        $"/admin/buses/{seeded.BusId}",
        $"/admin/drivers/{seeded.DriverId}",
        $"/admin/users/{seeded.UserId}",
    ];

    private static (HttpMethod Method, string Path, object? Body)[] Mutations(SeededTenant seeded)
    {
        var unique = TestData.Unique();
        var bus = new { lineId = seeded.LineId, plate = "M" + unique, internalNumber = "99", vehicleType = "Micro", capacity = 30, status = "Active" };
        var driver = new
        {
            fullName = "Chofer",
            ci = "X" + unique,
            phone = "70000000",
            licenseNumber = "L1",
            licenseCategory = "C",
            licenseExpiresOn = "2030-01-01",
            status = "Suspended",
        };
        return
        [
            (HttpMethod.Post, "/admin/lines", new { code = "Z" + unique[..5], name = "Nueva", color = "#000000" }),
            (HttpMethod.Put, $"/admin/lines/{seeded.LineId}", new { code = "105", name = "Cambiada", color = "#000000", active = false, version = 1u }),
            (HttpMethod.Post, "/admin/owners", new { fullName = "Nuevo" }),
            (HttpMethod.Put, $"/admin/owners/{seeded.OwnerId}", new { fullName = "Cambiado", version = 1u }),
            (HttpMethod.Delete, $"/admin/owners/{seeded.OwnerId}", null),
            (HttpMethod.Post, "/admin/buses", bus),
            (HttpMethod.Put, $"/admin/buses/{seeded.BusId}", new { bus.lineId, bus.plate, bus.internalNumber, bus.vehicleType, bus.capacity, status = "Retired", version = 1u }),
            (HttpMethod.Post, "/admin/drivers", driver),
            (HttpMethod.Put, $"/admin/drivers/{seeded.DriverId}", new
            {
                driver.fullName,
                driver.ci,
                driver.phone,
                driver.licenseNumber,
                driver.licenseCategory,
                driver.licenseExpiresOn,
                driver.status,
                version = 1u,
            }),
            (HttpMethod.Post, $"/admin/drivers/{seeded.DriverId}/pin/reset", new { }),
            (HttpMethod.Post, $"/admin/drivers/{seeded.DriverId}/device/unlink", new { }),
            (HttpMethod.Post, "/admin/users", new { email = $"n{unique.ToLowerInvariant()}@test.bo", fullName = "Nuevo", role = "TenantOperator" }),
            (HttpMethod.Put, $"/admin/users/{seeded.UserId}", new { fullName = "Cambiado", role = "TenantOperator", status = "Disabled", version = 1u }),
            (HttpMethod.Post, $"/admin/users/{seeded.UserId}/reset-access", new { }),
        ];
    }
}
