using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MiBus.Application.Identity.Login.Contracts;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Administration;

internal sealed record SignedInUser(SeededUser User, CookieJar Cookies);

internal static class AdminTestKit
{
    public static async Task<SignedInUser> SignInAsAsync(
        this IdentityApiFactory api,
        HttpClient client,
        Guid? tenantId,
        string role,
        CancellationToken cancellationToken)
    {
        var user = await api.CreateUserAsync(tenantId, cancellationToken, role);
        return new SignedInUser(user, await client.SignInAsync(api, user, cancellationToken));
    }

    public static async Task<HttpResponseMessage> SendAsAsync(
        this HttpClient client,
        HttpMethod method,
        string path,
        CookieJar? cookies,
        CancellationToken cancellationToken,
        object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (method != HttpMethod.Get)
        {
            request.Headers.Add("Origin", IdentityApiFactory.PanelOrigin);
        }

        cookies?.Apply(request);
        var response = await client.SendAsync(request, cancellationToken);
        cookies?.Update(response);
        return response;
    }

    public static Task<HttpResponseMessage> GetAsAsync(this HttpClient client, string path, SignedInUser actor, CancellationToken cancellationToken) =>
        client.SendAsAsync(HttpMethod.Get, path, actor.Cookies, cancellationToken);

    public static Task<HttpResponseMessage> PostAsAsync(this HttpClient client, string path, SignedInUser actor, CancellationToken cancellationToken, object? body = null) =>
        client.SendAsAsync(HttpMethod.Post, path, actor.Cookies, cancellationToken, body ?? new { });

    public static Task<HttpResponseMessage> PutAsAsync(this HttpClient client, string path, SignedInUser actor, CancellationToken cancellationToken, object body) =>
        client.SendAsAsync(HttpMethod.Put, path, actor.Cookies, cancellationToken, body);

    public static async Task<HttpResponseMessage> PutLatestAsAsync(
        this HttpClient client,
        string path,
        SignedInUser actor,
        CancellationToken cancellationToken,
        object body)
    {
        var version = 1u;
        using (var current = await client.GetAsAsync(path, actor, cancellationToken))
        {
            if (current.IsSuccessStatusCode)
            {
                using var document = JsonDocument.Parse(await current.Content.ReadAsStringAsync(cancellationToken));
                version = document.RootElement.GetProperty("version").GetUInt32();
            }
        }

        var json = JsonSerializer.SerializeToNode(body, body.GetType())!.AsObject();
        json["version"] = version;
        return await client.PutAsAsync(path, actor, cancellationToken, json);
    }

    public static Task<HttpResponseMessage> DeleteAsAsync(this HttpClient client, string path, SignedInUser actor, CancellationToken cancellationToken) =>
        client.SendAsAsync(HttpMethod.Delete, path, actor.Cookies, cancellationToken);

    public static async Task<T> ExpectAsync<T>(this HttpResponseMessage response, HttpStatusCode status, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(response.StatusCode == status, $"Se esperaba {(int)status} y llegó {(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, IdentitySeed.Json)!;
    }

    public static async Task<JsonElement> ExpectProblemAsync(
        this HttpResponseMessage response,
        HttpStatusCode status,
        CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        Assert.True(response.StatusCode == status, $"Se esperaba {(int)status} y llegó {(int)response.StatusCode}: {body}");
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    public static async Task ExpectDuplicateAsync(
        this HttpResponseMessage response,
        string field,
        string message,
        CancellationToken cancellationToken)
    {
        var problem = await response.ExpectProblemAsync(HttpStatusCode.Conflict, cancellationToken);
        Assert.Equal("duplicate", problem.GetProperty("type").GetString());
        Assert.Equal(message, problem.GetProperty("detail").GetString());
        Assert.Equal(field, problem.GetProperty("field").GetString());
    }

    public static async Task<string> PanelLoginStatusAsync(
        this HttpClient client,
        string email,
        string password,
        CancellationToken cancellationToken)
    {
        using var response = await client.PostJsonAsync("/auth/login", new { email, password }, cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            return $"{(int)response.StatusCode}:{await response.ProblemTypeAsync(cancellationToken)}";
        }

        return (await response.ReadAsync<LoginResponse>(cancellationToken)).Status.ToString();
    }

    public static async Task<DriverSessionResponse> DriverLoginAsync(
        this HttpClient client,
        string ci,
        string pin,
        string deviceId,
        CancellationToken cancellationToken)
    {
        using var response = await client.PostJsonAsync("/driver/auth/login", new { ci, pin, deviceId, deviceModel = "Moto G" }, cancellationToken, origin: null);
        return await response.ExpectAsync<DriverSessionResponse>(HttpStatusCode.OK, cancellationToken);
    }

    public static async Task<HttpStatusCode> DriverRefreshStatusAsync(
        this HttpClient client,
        DriverSessionResponse session,
        string deviceId,
        CancellationToken cancellationToken)
    {
        using var response = await client.PostJsonAsync(
            "/driver/auth/refresh",
            new { refreshToken = session.RefreshToken, deviceId },
            cancellationToken,
            origin: null);
        return response.StatusCode;
    }

    public static async Task<List<(string Action, string Data)>> AuditAsync(this PostgresFixture database, Guid entityId, CancellationToken cancellationToken)
    {
        await using var command = database.Admin.CreateCommand(
            "SELECT action, coalesce(data::text, '') FROM audit_logs WHERE entity_id = @id ORDER BY created_at, id");
        command.Parameters.AddWithValue("id", entityId);
        var rows = new List<(string, string)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add((reader.GetString(0), reader.GetString(1)));
        }

        return rows;
    }

    public static void AssertHasNoSecrets(IEnumerable<(string Action, string Data)> auditRows, params string[] secrets)
    {
        foreach (var (_, data) in auditRows)
        {
            Assert.DoesNotContain("hash", data, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("password", data, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\"pin\"", data, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("secret", data, StringComparison.OrdinalIgnoreCase);
            foreach (var secret in secrets)
            {
                Assert.DoesNotContain(secret, data, StringComparison.Ordinal);
            }
        }
    }
}
