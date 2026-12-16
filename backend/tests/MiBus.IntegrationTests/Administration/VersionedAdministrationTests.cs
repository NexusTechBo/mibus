using System.Net;
using MiBus.Application.Common;
using MiBus.Application.Identity.Users;
using MiBus.Application.Organization;
using MiBus.Application.Platform;
using MiBus.Domain.Identity;
using MiBus.Domain.Tenancy;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

public sealed class VersionedAdministrationTests(PostgresFixture database)
{
    private const string RefreshCookie = "__Secure-mibus_rt";

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lines_ExposeTheVersion_AndUpdatesRequireTheCurrentOne()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        using var created = await client.PostAsAsync("/admin/lines", admin, _ct, new { code = "7A", name = "Cala Cala", color = "#0E6B55" });
        var line = await created.ExpectAsync<LineResponse>(HttpStatusCode.Created, _ct);
        using var detail = await client.GetAsAsync($"/admin/lines/{line.Id}", admin, _ct);
        using var list = await client.GetAsAsync("/admin/lines?q=7A", admin, _ct);
        var loaded = await detail.ExpectAsync<LineResponse>(HttpStatusCode.OK, _ct);
        var listed = Assert.Single((await list.ExpectAsync<PagedResult<LineResponse>>(HttpStatusCode.OK, _ct)).Items);

        using var withoutVersion = await client.PutAsAsync($"/admin/lines/{line.Id}", admin, _ct, new { code = "7A", name = "Sin versión", color = "#0E6B55", active = true });
        using var zeroVersion = await client.PutAsAsync($"/admin/lines/{line.Id}", admin, _ct, new { code = "7A", name = "Cero", color = "#0E6B55", active = true, version = 0u });
        using var deactivate = await client.PutAsAsync($"/admin/lines/{line.Id}", admin, _ct, new { code = "7A", name = "Cala Cala", color = "#0E6B55", active = false, version = loaded.Version });
        using var stale = await client.PutAsAsync($"/admin/lines/{line.Id}", admin, _ct, new { code = "7A", name = "Reactivada", color = "#0E6B55", active = true, version = loaded.Version });

        Assert.NotEqual(0u, loaded.Version);
        Assert.Equal((line.Version, loaded.Version), (loaded.Version, listed.Version));
        Assert.Equal(HttpStatusCode.BadRequest, withoutVersion.StatusCode);
        await AssertVersionRequiredAsync(zeroVersion);
        var inactive = await deactivate.ExpectAsync<LineResponse>(HttpStatusCode.OK, _ct);
        Assert.NotEqual(loaded.Version, inactive.Version);
        await AssertConcurrencyConflictAsync(stale);
        using var after = await client.GetAsAsync($"/admin/lines/{line.Id}", admin, _ct);
        var current = await after.ExpectAsync<LineResponse>(HttpStatusCode.OK, _ct);
        Assert.Equal((false, "Cala Cala", inactive.Version), (current.Active, current.Name, current.Version));
    }

    [Fact]
    public async Task Users_ExposeTheVersion_AndAStaleOneDoesNotEnableADisabledUser()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var target = await api.CreateUserAsync(tenant.Id, _ct, "TenantOperator");
        using var detail = await client.GetAsAsync($"/admin/users/{target.Id}", admin, _ct);
        using var list = await client.GetAsAsync($"/admin/users?q={target.Email}", admin, _ct);
        var loaded = await detail.ExpectAsync<UserResponse>(HttpStatusCode.OK, _ct);
        var listed = Assert.Single((await list.ExpectAsync<PagedResult<UserResponse>>(HttpStatusCode.OK, _ct)).Items);

        using var withoutVersion = await client.PutAsAsync($"/admin/users/{target.Id}", admin, _ct, new { fullName = "Ana", role = "TenantOperator", status = "Active" });
        using var zeroVersion = await client.PutAsAsync($"/admin/users/{target.Id}", admin, _ct, new { fullName = "Ana", role = "TenantOperator", status = "Active", version = 0u });
        using var disable = await client.PutAsAsync($"/admin/users/{target.Id}", admin, _ct, new { fullName = "Usuaria de Prueba", role = "TenantOperator", status = "Disabled", version = loaded.Version });
        using var stale = await client.PutAsAsync($"/admin/users/{target.Id}", admin, _ct, new { fullName = "Otra", role = "TenantOperator", status = "Active", version = loaded.Version });

        Assert.NotEqual(0u, loaded.Version);
        Assert.Equal(loaded.Version, listed.Version);
        Assert.Equal(HttpStatusCode.BadRequest, withoutVersion.StatusCode);
        await AssertVersionRequiredAsync(zeroVersion);
        var disabled = await disable.ExpectAsync<UserResponse>(HttpStatusCode.OK, _ct);
        Assert.NotEqual(loaded.Version, disabled.Version);
        await AssertConcurrencyConflictAsync(stale);
        Assert.Equal("Disabled|Usuaria de Prueba", await database.AdminScalarAsync<string>("SELECT status || '|' || full_name FROM users WHERE id = @id", target.Id, _ct));
        using var after = await client.GetAsAsync($"/admin/users/{target.Id}", admin, _ct);
        Assert.Equal(disabled.Version, (await after.ExpectAsync<UserResponse>(HttpStatusCode.OK, _ct)).Version);
        Assert.Equal(["user.disabled"], (await database.AuditAsync(target.Id, _ct)).Select(row => row.Action));
    }

    [Fact]
    public async Task Users_ALoginOfTheUser_MakesThePreviousVersionStale()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var target = await api.CreateUserAsync(tenant.Id, _ct, "TenantOperator");
        using var detail = await client.GetAsAsync($"/admin/users/{target.Id}", admin, _ct);
        var loaded = await detail.ExpectAsync<UserResponse>(HttpStatusCode.OK, _ct);

        await client.SignInAsync(api, target, _ct);
        using var stale = await client.PutAsAsync($"/admin/users/{target.Id}", admin, _ct, new { fullName = "Renombrada", role = "TenantOperator", status = "Active", version = loaded.Version });
        using var latest = await client.PutLatestAsAsync($"/admin/users/{target.Id}", admin, _ct, new { fullName = "Renombrada", role = "TenantOperator", status = "Active" });

        await AssertConcurrencyConflictAsync(stale);
        Assert.Equal("Renombrada", (await latest.ExpectAsync<UserResponse>(HttpStatusCode.OK, _ct)).FullName);
    }

    [Fact]
    public async Task Tenants_ExposeTheVersion_AndAStaleOneDoesNotReactivateASuspendedTenant()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var platform = await api.SignInAsAsync(client, null, "PlatformAdmin", _ct);
        var tenant = await database.CreateTenantAsync(_ct);
        var member = await api.CreateUserAsync(tenant.Id, _ct, "TenantOperator");
        var driver = await database.CreateDriverAsync(tenant.Id, _ct);
        var userStamp = await database.AdminScalarAsync<string>("SELECT security_stamp FROM users WHERE id = @id", member.Id, _ct);
        var driverStamp = await database.AdminScalarAsync<string>("SELECT security_stamp FROM drivers WHERE id = @id", driver.Id, _ct);
        using var detail = await client.GetAsAsync($"/platform/tenants/{tenant.Id}", platform, _ct);
        using var list = await client.GetAsAsync($"/platform/tenants?q={tenant.Slug}", platform, _ct);
        var loaded = await detail.ExpectAsync<TenantDetailResponse>(HttpStatusCode.OK, _ct);
        var listed = Assert.Single((await list.ExpectAsync<PagedResult<TenantResponse>>(HttpStatusCode.OK, _ct)).Items);

        using var withoutVersion = await client.PutAsAsync($"/platform/tenants/{tenant.Id}", platform, _ct, new { name = tenant.Name, status = "Active" });
        using var zeroVersion = await client.PutAsAsync($"/platform/tenants/{tenant.Id}", platform, _ct, new { name = tenant.Name, status = "Active", version = 0u });
        using var suspend = await client.PutAsAsync($"/platform/tenants/{tenant.Id}", platform, _ct, new { name = tenant.Name, status = "Suspended", version = loaded.Version });
        using var stale = await client.PutAsAsync($"/platform/tenants/{tenant.Id}", platform, _ct, new { name = "Reactivada", status = "Active", version = loaded.Version });

        Assert.NotEqual(0u, loaded.Version);
        Assert.Equal(loaded.Version, listed.Version);
        Assert.Equal(HttpStatusCode.BadRequest, withoutVersion.StatusCode);
        await AssertVersionRequiredAsync(zeroVersion);
        var suspended = await suspend.ExpectAsync<TenantResponse>(HttpStatusCode.OK, _ct);
        Assert.Equal(TenantStatus.Suspended, suspended.Status);
        Assert.NotEqual(loaded.Version, suspended.Version);
        await AssertConcurrencyConflictAsync(stale);
        Assert.Equal($"Suspended|{tenant.Name}", await database.AdminScalarAsync<string>("SELECT status || '|' || name FROM tenants WHERE id = @id", tenant.Id, _ct));
        Assert.NotEqual(userStamp, await database.AdminScalarAsync<string>("SELECT security_stamp FROM users WHERE id = @id", member.Id, _ct));
        Assert.NotEqual(driverStamp, await database.AdminScalarAsync<string>("SELECT security_stamp FROM drivers WHERE id = @id", driver.Id, _ct));
        using var after = await client.GetAsAsync($"/platform/tenants/{tenant.Id}", platform, _ct);
        Assert.Equal(suspended.Version, (await after.ExpectAsync<TenantDetailResponse>(HttpStatusCode.OK, _ct)).Version);
    }

    [Fact]
    public async Task TwoAdminsDemotingEachOtherAtTheSameTime_OnlyOneSucceeds()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        for (var round = 0; round < 3; round++)
        {
            var tenant = await database.CreateTenantAsync(_ct);
            var first = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
            var second = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
            var firstVersion = await VersionAsync(client, first, first.User.Id);
            var secondVersion = await VersionAsync(client, first, second.User.Id);

            var responses = await Task.WhenAll(
                client.PutAsAsync($"/admin/users/{second.User.Id}", first, _ct, new { fullName = "Segunda", role = "TenantOperator", status = "Active", version = secondVersion }),
                client.PutAsAsync($"/admin/users/{first.User.Id}", second, _ct, new { fullName = "Primera", role = "TenantOperator", status = "Active", version = firstVersion }));

            Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
            Assert.Equal(1L, await database.AdminScalarAsync<long>(
                "SELECT count(*) FROM users WHERE tenant_id = @id AND role = 'TenantAdmin' AND status = 'Active'", tenant.Id, _ct));
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task SuspendingATenantWhileItsUsersAreEdited_DoesNotDeadlock()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var platform = await api.SignInAsAsync(client, null, "PlatformAdmin", _ct);
        for (var round = 0; round < 3; round++)
        {
            var tenant = await database.CreateTenantAsync(_ct);
            var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
            await api.CreateUserAsync(tenant.Id, _ct, "TenantAdmin");
            var targets = new List<SeededUser>();
            for (var index = 0; index < 4; index++)
            {
                targets.Add(await api.CreateUserAsync(tenant.Id, _ct, index % 2 == 0 ? "TenantAdmin" : "TenantOperator"));
            }

            var versions = new List<uint>();
            foreach (var target in targets)
            {
                versions.Add(await VersionAsync(client, admin, target.Id));
            }

            using var tenantDetail = await client.GetAsAsync($"/platform/tenants/{tenant.Id}", platform, _ct);
            var tenantVersion = (await tenantDetail.ExpectAsync<TenantDetailResponse>(HttpStatusCode.OK, _ct)).Version;

            var edits = targets.Select((target, index) => client.PutAsAsync(
                $"/admin/users/{target.Id}",
                admin,
                _ct,
                new { fullName = "Renombrada " + index, role = "TenantOperator", status = "Active", version = versions[index] }));
            var suspension = client.PutAsAsync($"/platform/tenants/{tenant.Id}", platform, _ct, new { name = tenant.Name, status = "Suspended", version = tenantVersion });
            var responses = await Task.WhenAll([suspension, .. edits]);

            Assert.Equal(HttpStatusCode.OK, responses[0].StatusCode);
            foreach (var response in responses.Skip(1))
            {
                var body = await response.Content.ReadAsStringAsync(_ct);
                Assert.True(
                    response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Forbidden
                        || (response.StatusCode == HttpStatusCode.Conflict && !body.Contains("\"type\":\"conflict\"", StringComparison.Ordinal)),
                    $"{(int)response.StatusCode}: {body}");
            }

            Assert.Equal("Suspended", await database.AdminScalarAsync<string>("SELECT status FROM tenants WHERE id = @id", tenant.Id, _ct));
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task PlatformResetOfATenantAdmin_ClearsMfaAndCodes_EndsSessions_AndIsAudited()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var platform = await api.SignInAsAsync(client, null, "PlatformAdmin", _ct);
        var tenant = await database.CreateTenantAsync(_ct);
        var target = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        await database.ExecuteAsync(
            "INSERT INTO user_recovery_codes (id, user_id, code_hash, created_at) VALUES (gen_random_uuid(), @id, sha256('codigo'::bytea), now())",
            target.User.Id,
            _ct);
        var stamp = await database.AdminScalarAsync<string>("SELECT security_stamp FROM users WHERE id = @id", target.User.Id, _ct);

        using var reset = await client.PostAsAsync($"/platform/tenants/{tenant.Id}/admins/{target.User.Id}/reset-access", platform, _ct);
        var temporary = await reset.ExpectAsync<TemporaryPasswordResponse>(HttpStatusCode.OK, _ct);
        using var refresh = await client.PostJsonAsync("/auth/refresh", null, _ct, target.Cookies);

        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        Assert.Null(target.Cookies[RefreshCookie]);
        Assert.Equal(nameof(Application.Identity.Login.Contracts.LoginStatus.PasswordChangeRequired), await client.PanelLoginStatusAsync(target.User.Email, temporary.TemporaryPassword, _ct));
        Assert.Equal(0L, await database.AdminScalarAsync<long>("SELECT count(*) FROM user_recovery_codes WHERE user_id = @id", target.User.Id, _ct));
        Assert.Null(await database.AdminScalarAsync<string>("SELECT totp_secret_enc FROM users WHERE id = @id", target.User.Id, _ct));
        Assert.Null(await database.AdminScalarAsync<DateTime?>("SELECT totp_enabled_at FROM users WHERE id = @id", target.User.Id, _ct));
        Assert.NotEqual(stamp, await database.AdminScalarAsync<string>("SELECT security_stamp FROM users WHERE id = @id", target.User.Id, _ct));
        var audit = await database.AuditAsync(target.User.Id, _ct);
        Assert.Contains(audit, row => row.Action == "user.access_reset" && row.Data.Contains("\"removedRecoveryCodes\": 1", StringComparison.Ordinal));
        AdminTestKit.AssertHasNoSecrets(audit, temporary.TemporaryPassword);
        Assert.Equal(platform.User.Id, await database.AdminScalarAsync<Guid>(
            "SELECT actor_id FROM audit_logs WHERE entity_id = @id AND action = 'user.access_reset'", target.User.Id, _ct));
        Assert.Equal(tenant.Id, await database.AdminScalarAsync<Guid>(
            "SELECT tenant_id FROM audit_logs WHERE entity_id = @id AND action = 'user.access_reset'", target.User.Id, _ct));
    }

    [Fact]
    public async Task PlatformResetOfATenantAdmin_IsOnlyForTenantAdminsOfThatTenant_AndOnlyForPlatformAdmins()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var platform = await api.SignInAsAsync(client, null, "PlatformAdmin", _ct);
        var tenant = await database.CreateTenantAsync(_ct);
        var tenantAdmin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var operatorUser = await api.CreateUserAsync(tenant.Id, _ct, "TenantOperator");
        var foreignAdmin = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct, "TenantAdmin");
        var otherAdmin = await api.CreateUserAsync(tenant.Id, _ct, "TenantAdmin");

        using var asOperator = await client.PostAsAsync($"/platform/tenants/{tenant.Id}/admins/{operatorUser.Id}/reset-access", platform, _ct);
        using var otherTenant = await client.PostAsAsync($"/platform/tenants/{tenant.Id}/admins/{foreignAdmin.Id}/reset-access", platform, _ct);
        using var missing = await client.PostAsAsync($"/platform/tenants/{tenant.Id}/admins/{Guid.CreateVersion7()}/reset-access", platform, _ct);
        using var byTenantAdmin = await client.PostAsAsync($"/platform/tenants/{tenant.Id}/admins/{otherAdmin.Id}/reset-access", tenantAdmin, _ct);

        Assert.Equal(HttpStatusCode.NotFound, asOperator.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherTenant.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, byTenantAdmin.StatusCode);
        Assert.Equal(0L, await database.CountAuditAsync("user.access_reset", operatorUser.Id, _ct));
        Assert.Equal(0L, await database.CountAuditAsync("user.access_reset", foreignAdmin.Id, _ct));
        Assert.Equal(0L, await database.CountAuditAsync("user.access_reset", otherAdmin.Id, _ct));
        Assert.NotNull(await database.AdminScalarAsync<string>("SELECT totp_secret_enc FROM users WHERE id = @id", otherAdmin.Id, _ct));
    }

    private async Task<uint> VersionAsync(HttpClient client, SignedInUser actor, Guid userId)
    {
        using var response = await client.GetAsAsync($"/admin/users/{userId}", actor, _ct);
        return (await response.ExpectAsync<UserResponse>(HttpStatusCode.OK, _ct)).Version;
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
