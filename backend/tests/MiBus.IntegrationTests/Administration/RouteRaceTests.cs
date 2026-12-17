using System.Data.Common;
using System.Net;
using System.Text;
using MiBus.Api.Routes;
using MiBus.Application.Organization;
using MiBus.Application.Routes;
using MiBus.Domain.Routes;
using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace MiBus.IntegrationTests.Administration;

public sealed class RouteRaceTests(PostgresFixture database)
{
    private const double Longitude = -66.18;
    private const double Latitude = -17.42;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("DELETE")]
    [InlineData("PUT")]
    public async Task ChangingADraftWithLandmarks_PublishedRightBeforeItIsLocked_Is409NeverA500(string method)
    {
        var publisher = new PublishBeforeRouteLock(database);
        await using var api = new IdentityApiFactory(
            database,
            configureServices: services => services.ConfigureDbContext<MiBusDbContext>(options => options.AddInterceptors(publisher)));
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var lineId = await CreateLineAsync(client, admin);
        var coordinates = RouteTestData.NorthwardLine(Longitude, Latitude, 1000);
        var body = new
        {
            lineId,
            direction = "Outbound",
            geometry = new { type = "LineString", coordinates },
            landmarks = new[] { new { name = "Plaza", point = new { type = "Point", coordinates = coordinates[1] } } },
        };
        using var created = await client.PostAsAsync("/admin/routes", admin, _ct, body);
        var draft = await created.ExpectAsync<RouteResponse>(HttpStatusCode.Created, _ct);

        publisher.Arm(draft.Id);
        using var response = method == "DELETE"
            ? await client.DeleteAsAsync($"/admin/routes/{draft.Id}?rowVersion={draft.RowVersion}", admin, _ct)
            : await client.PutAsAsync(
                $"/admin/routes/{draft.Id}", admin, _ct, new { body.geometry, rowVersion = draft.RowVersion, landmarks = Array.Empty<object>() });

        Assert.True(publisher.Fired, "La publicación concurrente no se ejecutó.");
        var problem = await response.ExpectProblemAsync(HttpStatusCode.Conflict, _ct);
        Assert.Equal("conflict", problem.GetProperty("type").GetString());
        using var after = await client.GetAsAsync($"/admin/routes/{draft.Id}", admin, _ct);
        var route = await after.ExpectAsync<RouteResponse>(HttpStatusCode.OK, _ct);
        Assert.Equal(RouteStatus.Published, route.Status);
        Assert.Single(route.Landmarks);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    public async Task HugeRouteBodies_AreRejectedWith413(string method)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var tenant = await database.CreateTenantAsync(_ct);
        var admin = await api.SignInAsAsync(client, tenant.Id, "TenantAdmin", _ct);
        var lineId = await CreateLineAsync(client, admin);
        var json = new StringBuilder($$"""{"lineId":"{{lineId}}","direction":"Outbound","geometry":{"type":"LineString","coordinates":[""");
        for (var index = 0; index < 60_000; index++)
        {
            json.Append(index == 0 ? string.Empty : ",").Append("[-66.1612345678901,-17.4012345678901]");
        }

        json.Append("]}}");
        using var request = new HttpRequestMessage(
            method == "POST" ? HttpMethod.Post : HttpMethod.Put,
            method == "POST" ? "/admin/routes" : $"/admin/routes/{Guid.NewGuid()}");
        request.Content = new StringContent(json.ToString(), Encoding.UTF8, "application/json");
        request.Headers.Add("Origin", IdentityApiFactory.PanelOrigin);
        admin.Cookies.Apply(request);

        using var response = await client.SendAsync(request, _ct);

        Assert.True(json.Length > RouteEndpoints.MaxBodyBytes);
        var problem = await response.ExpectProblemAsync(HttpStatusCode.RequestEntityTooLarge, _ct);
        Assert.Equal("payload-too-large", problem.GetProperty("type").GetString());
    }

    private async Task<Guid> CreateLineAsync(HttpClient client, SignedInUser admin)
    {
        using var response = await client.PostAsAsync("/admin/lines", admin, _ct, new { code = "C" + TestData.Unique(4), name = "Línea de carrera", color = "#123456" });
        return (await response.ExpectAsync<LineResponse>(HttpStatusCode.Created, _ct)).Id;
    }

    private sealed class PublishBeforeRouteLock(PostgresFixture database) : DbCommandInterceptor
    {
        private Guid _routeId;
        private int _armed;

        public bool Fired { get; private set; }

        public void Arm(Guid routeId)
        {
            _routeId = routeId;
            Interlocked.Exchange(ref _armed, 1);
        }

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            await PublishIfArmedAsync(command, cancellationToken);
            return result;
        }

        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            await PublishIfArmedAsync(command, cancellationToken);
            return result;
        }

        private async Task PublishIfArmedAsync(DbCommand command, CancellationToken cancellationToken)
        {
            if (!command.CommandText.Contains("FROM routes WHERE id", StringComparison.Ordinal)
                || !command.CommandText.Contains("FOR UPDATE", StringComparison.Ordinal)
                || Interlocked.Exchange(ref _armed, 0) == 0)
            {
                return;
            }

            await using var publish = database.Admin.CreateCommand(
                "UPDATE routes SET status = 'Published', published_at = now() WHERE id = @id AND status = 'Draft'");
            publish.Parameters.AddWithValue("id", _routeId);
            Fired = await publish.ExecuteNonQueryAsync(cancellationToken) == 1;
        }
    }
}
