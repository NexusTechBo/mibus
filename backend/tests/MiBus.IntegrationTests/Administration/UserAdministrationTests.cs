using System.Net;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.Application.Identity.Users;
using MiBus.Domain.Identity;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

public sealed class UserAdministrationTests(PostgresFixture database)
{
    private const string RefreshCookie = "__Secure-mibus_rt";

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateUser_ReturnsATemporaryPassword_AndTheFirstLoginRequiresChangingItThenMfaSetup()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var email = $"Op{TestData.Unique()}@Central.BO";

        using var response = await client.PostAsAsync("/admin/users", admin, _ct, new { email, fullName = "Oscar Vargas", role = "TenantOperator" });
        var created = await response.ExpectAsync<CreateUserResponse>(HttpStatusCode.Created, _ct);
        var start = await client.StartLoginAsync(new SeededUser(created.User.Id, tenant.Id, email, created.TemporaryPassword, []), _ct);
        using var initial = await client.PostJsonAsync(
            "/auth/password/initial",
            new { challengeToken = start.ChallengeToken, newPassword = "clave-definitiva-123" },
            _ct);
        var next = await initial.ReadAsync<LoginResponse>(_ct);

        Assert.Equal(email.ToLowerInvariant(), created.User.Email);
        Assert.Equal((UserRole.TenantOperator, UserStatus.Active, true, false), (created.User.Role, created.User.Status, created.User.MustChangePassword, created.User.MfaEnabled));
        Assert.True(created.TemporaryPassword.Length >= 10);
        Assert.Equal(LoginStatus.PasswordChangeRequired, start.Status);
        Assert.Equal(LoginStatus.MfaSetupRequired, next.Status);
        var audit = await database.AuditAsync(created.User.Id, _ct);
        Assert.Contains(audit, row => row.Action == "user.created");
        AdminTestKit.AssertHasNoSecrets(audit, created.TemporaryPassword);
    }

    [Fact]
    public async Task CreateUser_WithAnEmailUsedInAnotherTenant_Returns409()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var other = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct, "TenantOperator");
        var admin = await api.SignInAsAsync(client, (await database.CreateTenantAsync(_ct)).Id, "TenantAdmin", _ct);

        using var response = await client.PostAsAsync("/admin/users", admin, _ct, new { email = other.Email.ToUpperInvariant(), fullName = "Copia", role = "TenantAdmin" });

        await response.ExpectDuplicateAsync("email", "Ese correo ya está registrado.", _ct);
    }

    [Fact]
    public async Task AUserCannotChangeTheirOwnRoleOrStatus()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        await api.CreateUserAsync(tenant.Id, _ct, "TenantAdmin");

        using var demote = await client.PutLatestAsAsync($"/admin/users/{admin.User.Id}", admin, _ct, new { fullName = "Yo", role = "TenantOperator", status = "Active" });
        using var disable = await client.PutLatestAsAsync($"/admin/users/{admin.User.Id}", admin, _ct, new { fullName = "Yo", role = "TenantAdmin", status = "Disabled" });
        using var rename = await client.PutLatestAsAsync($"/admin/users/{admin.User.Id}", admin, _ct, new { fullName = "Yo Misma", role = "TenantAdmin", status = "Active" });

        Assert.Equal(TenantUserService.SelfChangeMessage, (await demote.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("detail").GetString());
        Assert.Equal(HttpStatusCode.Conflict, disable.StatusCode);
        Assert.Equal("Yo Misma", (await rename.ExpectAsync<UserResponse>(HttpStatusCode.OK, _ct)).FullName);
    }

    [Fact]
    public async Task TheLastActiveAdminCannotBeDemotedOrDisabled()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var actor = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var other = await api.CreateUserAsync(tenant.Id, _ct, "TenantAdmin");
        await database.ExecuteAsync("UPDATE users SET status = 'Disabled' WHERE id = @id", actor.User.Id, _ct);

        using var demote = await client.PutLatestAsAsync($"/admin/users/{other.Id}", actor, _ct, new { fullName = "Otra", role = "TenantOperator", status = "Active" });
        using var disable = await client.PutLatestAsAsync($"/admin/users/{other.Id}", actor, _ct, new { fullName = "Otra", role = "TenantAdmin", status = "Disabled" });

        Assert.Equal(TenantUserService.LastAdminMessage, (await demote.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("detail").GetString());
        Assert.Equal(TenantUserService.LastAdminMessage, (await disable.ExpectProblemAsync(HttpStatusCode.Conflict, _ct)).GetProperty("detail").GetString());
        Assert.Equal("TenantAdmin", await database.AdminScalarAsync<string>("SELECT role FROM users WHERE id = @id", other.Id, _ct));
    }

    [Fact]
    public async Task ChangingRoleAndDisabling_EndTheTargetSessions_AndAreAudited()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var target = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);

        using var demote = await client.PutLatestAsAsync($"/admin/users/{target.User.Id}", admin, _ct, new { fullName = "Ana", role = "TenantOperator", status = "Active" });
        using var refreshAfterDemote = await client.PostJsonAsync("/auth/refresh", null, _ct, target.Cookies);
        using var disable = await client.PutLatestAsAsync($"/admin/users/{target.User.Id}", admin, _ct, new { fullName = "Ana", role = "TenantOperator", status = "Disabled" });
        var loginWhileDisabled = await client.PanelLoginStatusAsync(target.User.Email, target.User.Password, _ct);
        using var enable = await client.PutLatestAsAsync($"/admin/users/{target.User.Id}", admin, _ct, new { fullName = "Ana", role = "TenantOperator", status = "Active" });

        Assert.Equal(UserRole.TenantOperator, (await demote.ExpectAsync<UserResponse>(HttpStatusCode.OK, _ct)).Role);
        Assert.Equal(HttpStatusCode.Unauthorized, refreshAfterDemote.StatusCode);
        Assert.Equal(UserStatus.Disabled, (await disable.ExpectAsync<UserResponse>(HttpStatusCode.OK, _ct)).Status);
        Assert.Equal("401:invalid-credentials", loginWhileDisabled);
        Assert.Equal(UserStatus.Active, (await enable.ExpectAsync<UserResponse>(HttpStatusCode.OK, _ct)).Status);
        var actions = (await database.AuditAsync(target.User.Id, _ct)).Select(row => row.Action).ToList();
        Assert.Contains("user.updated", actions);
        Assert.Contains("user.role_changed", actions);
        Assert.Contains("user.disabled", actions);
        Assert.Contains("user.enabled", actions);
    }

    [Fact]
    public async Task ResetAccess_EndsSessions_ClearsMfaAndRecoveryCodes_AndRequiresTheFullSetupAgain()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var target = await api.SignInAsAsync(client, tenant.Id, "TenantOperator", _ct);
        await database.ExecuteAsync(
            "INSERT INTO user_recovery_codes (id, user_id, code_hash, created_at) VALUES (gen_random_uuid(), @id, sha256('codigo'::bytea), now())",
            target.User.Id,
            _ct);

        using var reset = await client.PostAsAsync($"/admin/users/{target.User.Id}/reset-access", admin, _ct);
        var temporary = await reset.ExpectAsync<TemporaryPasswordResponse>(HttpStatusCode.OK, _ct);
        using var refresh = await client.PostJsonAsync("/auth/refresh", null, _ct, target.Cookies);
        var oldPassword = await client.PanelLoginStatusAsync(target.User.Email, target.User.Password, _ct);
        var start = await client.StartLoginAsync(target.User with { Password = temporary.TemporaryPassword }, _ct);
        using var initial = await client.PostJsonAsync(
            "/auth/password/initial",
            new { challengeToken = start.ChallengeToken, newPassword = "clave-nueva-456789" },
            _ct);
        var next = await initial.ReadAsync<LoginResponse>(_ct);

        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        Assert.Null(target.Cookies[RefreshCookie]);
        Assert.Equal("401:invalid-credentials", oldPassword);
        Assert.Equal(LoginStatus.PasswordChangeRequired, start.Status);
        Assert.Equal(LoginStatus.MfaSetupRequired, next.Status);
        Assert.Equal(0L, await database.AdminScalarAsync<long>("SELECT count(*) FROM user_recovery_codes WHERE user_id = @id", target.User.Id, _ct));
        Assert.Null(await database.AdminScalarAsync<string>("SELECT totp_secret_enc FROM users WHERE id = @id", target.User.Id, _ct));
        var audit = await database.AuditAsync(target.User.Id, _ct);
        Assert.Contains(audit, row => row.Action == "user.access_reset" && row.Data.Contains("\"removedRecoveryCodes\": 1", StringComparison.Ordinal));
        AdminTestKit.AssertHasNoSecrets(audit, temporary.TemporaryPassword);
        Assert.Equal(tenant.Id, await database.AdminScalarAsync<Guid>(
            "SELECT tenant_id FROM audit_logs WHERE entity_id = @id AND action = 'user.access_reset'", target.User.Id, _ct));
    }

    [Fact]
    public async Task ResetAccess_OnYourself_Is409_AndOnAnotherTenant_Is404()
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var foreign = await api.CreateUserAsync((await database.CreateTenantAsync(_ct)).Id, _ct, "TenantOperator");
        var platformAdmin = await api.CreateUserAsync(null, _ct, "PlatformAdmin");

        using var self = await client.PostAsAsync($"/admin/users/{admin.User.Id}/reset-access", admin, _ct);
        using var other = await client.PostAsAsync($"/admin/users/{foreign.Id}/reset-access", admin, _ct);
        using var platform = await client.PostAsAsync($"/admin/users/{platformAdmin.Id}/reset-access", admin, _ct);

        Assert.Equal(HttpStatusCode.Conflict, self.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, platform.StatusCode);
    }
}
