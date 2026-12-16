using System.Net;
using MiBus.Application.Common;
using MiBus.Application.Fleet;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.Application.Identity.Users;
using MiBus.Application.Platform;
using MiBus.Domain.Tenancy;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

public sealed class PlatformTenantTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateTenant_CreatesItsFirstAdmin_WhoCanCompleteTheFirstLogin()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var platform = await api.SignInAsAsync(client, null, "PlatformAdmin", _ct);
        var slug = "central-" + TestData.Unique().ToLowerInvariant();
        var email = $"admin{TestData.Unique().ToLowerInvariant()}@central.bo";

        using var response = await client.PostAsAsync(
            "/platform/tenants",
            platform,
            _ct,
            new { name = "Central  Norte", slug = slug.ToUpperInvariant(), admin = new { email, fullName = "Ana Rojas" } });
        var created = await response.ExpectAsync<CreateTenantResponse>(HttpStatusCode.Created, _ct);
        using var duplicate = await client.PostAsAsync(
            "/platform/tenants",
            platform,
            _ct,
            new { name = "Copia", slug, admin = new { email = "otra" + email, fullName = "Otra" } });
        var start = await client.StartLoginAsync(new SeededUser(created.Admin.Id, created.Tenant.Id, email, created.AdminTemporaryPassword, []), _ct);
        using var initial = await client.PostJsonAsync(
            "/auth/password/initial",
            new { challengeToken = start.ChallengeToken, newPassword = "clave-definitiva-123" },
            _ct);
        var next = await initial.ReadAsync<LoginResponse>(_ct);
        using var detail = await client.GetAsAsync($"/platform/tenants/{created.Tenant.Id}", platform, _ct);

        Assert.Equal(("Central Norte", slug, TenantStatus.Active), (created.Tenant.Name, created.Tenant.Slug, created.Tenant.Status));
        Assert.Equal($"/platform/tenants/{created.Tenant.Id}", response.Headers.Location?.OriginalString);
        await duplicate.ExpectDuplicateAsync("slug", "Ya existe una central con ese identificador.", _ct);
        Assert.Equal(LoginStatus.PasswordChangeRequired, start.Status);
        Assert.Equal(LoginStatus.MfaSetupRequired, next.Status);
        Assert.Equal(created.Admin.Id, Assert.Single((await detail.ExpectAsync<TenantDetailResponse>(HttpStatusCode.OK, _ct)).Admins).Id);
        Assert.Equal(created.Tenant.Id, await database.AdminScalarAsync<Guid>("SELECT tenant_id FROM users WHERE id = @id", created.Admin.Id, _ct));

        var tenantAudit = await database.AuditAsync(created.Tenant.Id, _ct);
        Assert.Equal("tenant.created", Assert.Single(tenantAudit).Action);
        Assert.Equal(platform.User.Id, await database.AdminScalarAsync<Guid>(
            "SELECT actor_id FROM audit_logs WHERE entity_id = @id AND action = 'tenant.created' AND tenant_id IS NULL", created.Tenant.Id, _ct));
        var adminAudit = await database.AuditAsync(created.Admin.Id, _ct);
        Assert.Contains(adminAudit, row => row.Action == "user.created");
        AdminTestKit.AssertHasNoSecrets(adminAudit, created.AdminTemporaryPassword);
    }

    [Fact]
    public async Task ListTenants_IsPaginated_AndOnlyForPlatformAdmins()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var platform = await api.SignInAsAsync(client, null, "PlatformAdmin", _ct);
        var tenant = await database.CreateTenantAsync(_ct);
        var operatorUser = await api.SignInAsAsync(client, tenant.Id, "TenantOperator", _ct);

        using var page = await client.GetAsAsync($"/platform/tenants?pageSize=1&q={tenant.Slug}", platform, _ct);
        using var forbidden = await client.GetAsAsync("/platform/tenants", operatorUser, _ct);
        using var missing = await client.GetAsAsync($"/platform/tenants/{Guid.CreateVersion7()}", platform, _ct);

        var result = await page.ExpectAsync<PagedResult<TenantResponse>>(HttpStatusCode.OK, _ct);
        Assert.Equal((1, 1), (result.Total, result.PageSize));
        Assert.Equal(tenant.Id, Assert.Single(result.Items).Id);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task SuspendingATenant_BlocksLoginsAndRefreshOfItsUsersAndDrivers_UntilReactivated()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var platform = await api.SignInAsAsync(client, null, "PlatformAdmin", _ct);
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var ci = "7" + TestData.Unique(6);
        using var driverResponse = await client.PostAsAsync(
            "/admin/drivers",
            admin,
            _ct,
            new { fullName = "Chofer", ci, phone = "70000003", licenseNumber = "L-" + ci, licenseCategory = "C", licenseExpiresOn = "2030-01-01" });
        var driver = await driverResponse.ExpectAsync<CreateDriverResponse>(HttpStatusCode.Created, _ct);
        var driverSession = await client.DriverLoginAsync(ci, driver.Pin, "dev-1", _ct);

        using var suspend = await client.PutLatestAsAsync($"/platform/tenants/{tenant.Id}", platform, _ct, new { name = tenant.Name, status = "Suspended" });
        using var userRefresh = await client.PostJsonAsync("/auth/refresh", null, _ct, admin.Cookies.Clone());
        var userLogin = await client.PanelLoginStatusAsync(admin.User.Email, admin.User.Password, _ct);
        var driverRefresh = await client.DriverRefreshStatusAsync(driverSession, "dev-1", _ct);
        using var driverLogin = await client.PostJsonAsync("/driver/auth/login", new { ci, pin = driver.Pin, deviceId = "dev-1" }, _ct, origin: null);
        using var reactivate = await client.PutLatestAsAsync($"/platform/tenants/{tenant.Id}", platform, _ct, new { name = "Renombrada", status = "Active" });
        var loginAfter = await client.PanelLoginStatusAsync(admin.User.Email, admin.User.Password, _ct);

        Assert.Equal(TenantStatus.Suspended, (await suspend.ExpectAsync<TenantResponse>(HttpStatusCode.OK, _ct)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, userRefresh.StatusCode);
        Assert.Equal("403:tenant-suspended", userLogin);
        Assert.Equal(HttpStatusCode.Unauthorized, driverRefresh);
        Assert.Equal("tenant-suspended", await driverLogin.ProblemTypeAsync(_ct));
        var reactivated = await reactivate.ExpectAsync<TenantResponse>(HttpStatusCode.OK, _ct);
        Assert.Equal((TenantStatus.Active, "Renombrada"), (reactivated.Status, reactivated.Name));
        Assert.Equal(nameof(LoginStatus.MfaRequired), loginAfter);
        Assert.Equal(
            new[] { "tenant.reactivated", "tenant.suspended", "tenant.updated" },
            (await database.AuditAsync(tenant.Id, _ct)).Select(row => row.Action).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task CreateTenantAdmin_RecoversATenantWithoutAdmins()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var platform = await api.SignInAsAsync(client, null, "PlatformAdmin", _ct);
        var tenant = await database.CreateTenantAsync(_ct);
        var email = $"rescate{TestData.Unique().ToLowerInvariant()}@central.bo";

        using var response = await client.PostAsAsync($"/platform/tenants/{tenant.Id}/admins", platform, _ct, new { email, fullName = "Rescate" });
        using var missing = await client.PostAsAsync($"/platform/tenants/{Guid.CreateVersion7()}/admins", platform, _ct, new { email = "x" + email, fullName = "X" });
        var created = await response.ExpectAsync<CreateUserResponse>(HttpStatusCode.Created, _ct);

        Assert.Equal(email, created.User.Email);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(
            nameof(LoginStatus.PasswordChangeRequired),
            await client.PanelLoginStatusAsync(email, created.TemporaryPassword, _ct));
    }
}
