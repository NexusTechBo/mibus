using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiBus.Application.Identity;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.Infrastructure.Identity;
using MiBus.IntegrationTests.Database;
using Microsoft.Extensions.DependencyInjection;
using OtpNet;

namespace MiBus.IntegrationTests.Identity;

internal sealed record SeededTenantRef(Guid Id, string Slug, string Name);

internal sealed record SeededUser(Guid Id, Guid? TenantId, string Email, string Password, byte[] TotpSecret);

internal sealed record SeededDriver(Guid Id, Guid TenantId, string Ci, string Pin);

internal static class IdentitySeed
{
    public const string DefaultPassword = "clave-de-prueba-123";
    public const string DefaultPin = "246810";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly AspNetPasswordHasher Hasher = new();

    public static async Task<SeededTenantRef> CreateTenantAsync(
        this PostgresFixture database,
        CancellationToken cancellationToken,
        string status = "Active")
    {
        var tenant = new SeededTenantRef(Guid.CreateVersion7(), "central-" + TestData.Unique().ToLowerInvariant(), "Central " + TestData.Unique(5));
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO tenants (id, name, slug, status, created_at, updated_at)
            VALUES (@id, @name, @slug, @status, now(), now())
            """);
        command.Parameters.AddWithValue("id", tenant.Id);
        command.Parameters.AddWithValue("name", tenant.Name);
        command.Parameters.AddWithValue("slug", tenant.Slug);
        command.Parameters.AddWithValue("status", status);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return tenant;
    }

    public static async Task<SeededUser> CreateUserAsync(
        this IdentityApiFactory api,
        Guid? tenantId,
        CancellationToken cancellationToken,
        string role = "TenantAdmin",
        bool mustChangePassword = false,
        bool withTotp = true,
        string password = DefaultPassword)
    {
        var id = Guid.CreateVersion7();
        var email = $"u{TestData.Unique().ToLowerInvariant()}@test.bo";
        var secret = RandomNumberGenerator.GetBytes(20);
        var protector = api.Services.GetRequiredService<ITotpSecretProtector>();

        await using var command = api.Database.Admin.CreateCommand("""
            INSERT INTO users (id, tenant_id, email, full_name, password_hash, must_change_password, totp_secret_enc,
                totp_enabled_at, role, status, failed_login_count, security_stamp, created_at, updated_at)
            VALUES (@id, @tenant, @email, 'Usuaria de Prueba', @hash, @must_change, @totp, @totp_enabled, @role, 'Active',
                0, @stamp, now(), now())
            """);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", tenantId is { } t ? t : DBNull.Value);
        command.Parameters.AddWithValue("email", email);
        command.Parameters.AddWithValue("hash", Hasher.Hash(password));
        command.Parameters.AddWithValue("must_change", mustChangePassword);
        command.Parameters.AddWithValue("totp", withTotp ? protector.Protect(secret, id) : DBNull.Value);
        command.Parameters.AddWithValue("totp_enabled", withTotp ? DateTimeOffset.UtcNow : DBNull.Value);
        command.Parameters.AddWithValue("role", role);
        command.Parameters.AddWithValue("stamp", Domain.Common.SecurityStamp.New());
        await command.ExecuteNonQueryAsync(cancellationToken);
        return new SeededUser(id, tenantId, email, password, secret);
    }

    public static async Task<SeededDriver> CreateDriverAsync(
        this PostgresFixture database,
        Guid tenantId,
        CancellationToken cancellationToken,
        string? ci = null,
        string pin = DefaultPin,
        string? deviceId = null,
        string status = "Active")
    {
        var driver = new SeededDriver(Guid.CreateVersion7(), tenantId, ci ?? "C" + TestData.Unique(), pin);
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO drivers (id, tenant_id, full_name, ci, phone, license_number, license_category, license_expires_on,
                pin_hash, device_id, device_bound_at, status, failed_login_count, security_stamp, created_at, updated_at)
            VALUES (@id, @tenant, 'Chofer de Prueba', @ci, '70000000', 'L' || @ci, 'C', '2030-01-01',
                @pin, @device, @bound_at, @status, 0, @stamp, now(), now())
            """);
        command.Parameters.AddWithValue("id", driver.Id);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("ci", driver.Ci);
        command.Parameters.AddWithValue("pin", Hasher.Hash(pin));
        command.Parameters.AddWithValue("device", (object?)deviceId ?? DBNull.Value);
        command.Parameters.AddWithValue("bound_at", deviceId is null ? DBNull.Value : DateTimeOffset.UtcNow);
        command.Parameters.AddWithValue("status", status);
        command.Parameters.AddWithValue("stamp", Domain.Common.SecurityStamp.New());
        await command.ExecuteNonQueryAsync(cancellationToken);
        return driver;
    }

    public static Task ExecuteAsync(this PostgresFixture database, string sql, Guid id, CancellationToken cancellationToken)
    {
        var command = database.Admin.CreateCommand(sql);
        command.Parameters.AddWithValue("id", id);
        return ExecuteAndDisposeAsync(command, cancellationToken);
    }

    public static async Task<long> CountAuditAsync(this PostgresFixture database, string action, Guid entityId, CancellationToken cancellationToken)
    {
        await using var command = database.Admin.CreateCommand(
            "SELECT count(*) FROM audit_logs WHERE action = @action AND entity_id = @id");
        command.Parameters.AddWithValue("action", action);
        command.Parameters.AddWithValue("id", entityId);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }

    public static string Totp(byte[] secret, DateTimeOffset at) => new Totp(secret).ComputeTotp(at.UtcDateTime);

    public static async Task<T> ReadAsync<T>(this HttpResponseMessage response, CancellationToken cancellationToken) =>
        (await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken))!;

    public static async Task<string?> ProblemTypeAsync(this HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return document.RootElement.TryGetProperty("type", out var type) ? type.GetString() : null;
    }

    public static async Task<LoginResponse> StartLoginAsync(
        this HttpClient client,
        SeededUser user,
        CancellationToken cancellationToken,
        string? password = null)
    {
        using var response = await client.PostJsonAsync("/auth/login", new { email = user.Email, password = password ?? user.Password }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadAsync<LoginResponse>(cancellationToken);
    }

    public static async Task<CookieJar> SignInAsync(
        this HttpClient client,
        IdentityApiFactory api,
        SeededUser user,
        CancellationToken cancellationToken)
    {
        api.Clock.Advance(TimeSpan.FromSeconds(30));
        var start = await client.StartLoginAsync(user, cancellationToken);
        Assert.Equal(LoginStatus.MfaRequired, start.Status);

        var cookies = new CookieJar();
        using var response = await client.PostJsonAsync(
            "/auth/login/mfa",
            new { challengeToken = start.ChallengeToken, code = Totp(user.TotpSecret, api.Clock.Now) },
            cancellationToken,
            cookies);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return cookies;
    }

    private static async Task ExecuteAndDisposeAsync(Npgsql.NpgsqlCommand command, CancellationToken cancellationToken)
    {
        await using (command)
        {
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }
}
