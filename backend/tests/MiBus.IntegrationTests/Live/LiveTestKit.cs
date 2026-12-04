using System.Net;
using MiBus.Api.Auth;
using MiBus.Application.Identity;
using MiBus.Application.Tracking.Contracts;
using MiBus.Domain.Identity;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using MiBus.IntegrationTests.Tracking;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.IntegrationTests.Live;

internal static class LiveTestKit
{
    public static string PanelToken(this WebApplicationFactory<Program> api, Guid tenantId, UserRole role = UserRole.TenantOperator) =>
        api.Services.GetRequiredService<IAuthTokenIssuer>().IssuePanelAccessToken(Guid.CreateVersion7(), tenantId, role).Value;

    public static Task<BusMovedReceiver> StartPanelWithCookieAsync(
        this WebApplicationFactory<Program> api,
        Guid tenantId,
        CancellationToken cancellationToken,
        string? origin = IdentityApiFactory.PanelOrigin)
    {
        var headers = new Dictionary<string, string> { ["Cookie"] = $"{AuthCookies.AccessToken}={api.PanelToken(tenantId)}" };
        if (origin is not null)
        {
            headers["Origin"] = origin;
        }

        return api.StartReceiverAsync(cancellationToken, headers: headers);
    }

    public static PositionDto OnRoute(long seq, DateTimeOffset recordedAt, double northM, double eastM = 0) =>
        new(
            seq,
            TrackingScenario.RouteLatitude + (northM / RouteTestData.MetersPerDegreeLatitude),
            TrackingScenario.RouteLongitude + RouteTestData.OffsetLongitude(TrackingScenario.RouteLatitude, eastM),
            5,
            recordedAt,
            20,
            0);

    public static async Task<HttpResponseMessage> PutAsDriverAsync(
        this HttpClient client,
        string path,
        string token,
        object body,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = System.Net.Http.Json.JsonContent.Create(body) };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        return await client.SendAsync(request, cancellationToken);
    }

    public static async Task<T> EventuallyAsync<T>(Func<Task<T>> read, Func<T, bool> done, CancellationToken cancellationToken, int seconds = 30)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (true)
        {
            var value = await read();
            if (done(value) || DateTime.UtcNow > deadline)
            {
                return value;
            }

            await Task.Delay(250, cancellationToken);
        }
    }

    public static async Task<HttpStatusCode> StatusAsync(this HttpClient client, string path, CancellationToken cancellationToken, string? bearer = null)
    {
        using var response = await client.GetWithAsync(path, cancellationToken, bearer: bearer);
        return response.StatusCode;
    }
}
