using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using MiBus.Application.Public;
using MiBus.Domain;
using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.IntegrationTests.Public;

public sealed partial class PublicLinesTests(PostgresFixture database)
{
    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Nearby_ReturnsLinesWithinTheRadius_OrderedByDistance_WithEachDirection()
    {
        var (longitude, latitude) = IsolatedOrigin();
        var near = await PublishedLineAsync(longitude, latitude, eastM: 100, inboundEastM: 250);
        var middle = await PublishedLineAsync(longitude, latitude, eastM: 600);
        var far = await PublishedLineAsync(longitude, latitude, eastM: 1500);
        var hidden = await database.CreateLineAsync(_ct);
        await database.InsertRouteAsync(hidden, "Outbound", "Draft", 1, NorthwardWkt(longitude, latitude, 50), _ct);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var query = Inv($"/public/lines?lat={latitude + (500 / RouteTestData.MetersPerDegreeLatitude)}&lng={longitude}");

        var within800 = await GetAsync<List<PublicLineSummaryResponse>>(client, query + "&radiusM=800");
        var within2000 = await GetAsync<List<PublicLineSummaryResponse>>(client, query + "&radiusM=2000");
        var byDefault = await GetAsync<List<PublicLineSummaryResponse>>(client, query);

        var ids = within800.Select(l => l.Id).ToList();
        Assert.True(ids.IndexOf(near.LineId) is >= 0 and var nearIndex && nearIndex < ids.IndexOf(middle.LineId));
        Assert.DoesNotContain(far.LineId, ids);
        Assert.DoesNotContain(hidden.LineId, ids);
        Assert.Equal(ids, byDefault.Select(l => l.Id));
        Assert.Contains(far.LineId, within2000.Select(l => l.Id));
        Assert.Equal(within800.Select(MinDistance).Order(), within800.Select(MinDistance));

        var nearLine = within800.Single(l => l.Id == near.LineId);
        Assert.Equal([Direction.Outbound, Direction.Inbound], nearLine.Directions.Select(d => d.Direction));
        Assert.InRange(nearLine.Directions[0].DistanceM!.Value, 95, 105);
        Assert.InRange(nearLine.Directions[1].DistanceM!.Value, 245, 255);
        Assert.InRange(within800.Single(l => l.Id == middle.LineId).Directions.Single().DistanceM!.Value, 595, 605);
        Assert.InRange(within2000.Single(l => l.Id == far.LineId).Directions.Single().DistanceM!.Value, 1490, 1510);
    }

    [Fact]
    public async Task Search_ByCodeOrName_ReturnsVisibleLinesWithoutDistance()
    {
        var (longitude, latitude) = IsolatedOrigin();
        var line = await PublishedLineAsync(longitude, latitude, eastM: 0);
        var code = await database.AdminScalarAsync<string>("SELECT code FROM lines WHERE id = @id", line.LineId, _ct);
        var inactive = await database.CreateLineAsync(_ct, tenantId: line.TenantId, lineActive: false);
        var inactiveCode = await database.AdminScalarAsync<string>("SELECT code FROM lines WHERE id = @id", inactive.LineId, _ct);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        var found = await GetAsync<List<PublicLineSummaryResponse>>(client, $"/public/lines?q={code!.ToLowerInvariant()}");
        var notFound = await GetAsync<List<PublicLineSummaryResponse>>(client, $"/public/lines?q={inactiveCode}");

        var item = Assert.Single(found, l => l.Id == line.LineId);
        Assert.DoesNotContain(notFound, l => l.Id == inactive.LineId);
        Assert.Equal([new PublicLineDirectionResponse(Direction.Outbound, null, "Inicio")], item.Directions);
        Assert.Equal(await database.AdminScalarAsync<string>("SELECT name FROM tenants WHERE id = @id", line.TenantId, _ct), item.CentralName);
    }

    [Fact]
    public async Task Nearby_WithMoreThan100RoutesAround_KeepsBothDirectionsAndFindsSearchedLinesBeyondTheCut()
    {
        var longitude = -66.46 + (Random.Shared.NextDouble() * 0.02);
        var latitude = -17.67 + (Random.Shared.NextDouble() * 0.02);
        var tenant = await database.CreateLineAsync(_ct);
        var fillers = new List<Guid>();
        for (var index = 0; index < 60; index++)
        {
            var line = await database.CreateLineAsync(_ct, tenantId: tenant.TenantId, code: "N" + index);
            await database.InsertRouteAsync(line, "Outbound", "Published", 1, NorthwardWkt(longitude, latitude, 100 + (10 * index)), _ct);
            await database.InsertRouteAsync(line, "Inbound", "Published", 1, NorthwardWkt(longitude, latitude, 800 + (10 * index)), _ct);
            fillers.Add(line.LineId);
        }

        var target = await database.CreateLineAsync(_ct, tenantId: tenant.TenantId, code: "Z");
        await database.InsertRouteAsync(target, "Outbound", "Published", 1, NorthwardWkt(longitude, latitude, 1500), _ct);
        await database.InsertRouteAsync(target, "Inbound", "Published", 1, NorthwardWkt(longitude, latitude, 1600), _ct);
        var targetCode = await database.AdminScalarAsync<string>("SELECT code FROM lines WHERE id = @id", target.LineId, _ct);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var query = Inv($"/public/lines?lat={latitude + (500 / RouteTestData.MetersPerDegreeLatitude)}&lng={longitude}&radiusM=2000");

        var nearest = await GetAsync<List<PublicLineSummaryResponse>>(client, query);
        var searched = await GetAsync<List<PublicLineSummaryResponse>>(client, query + "&q=" + targetCode);

        var returnedFillers = nearest.Where(l => fillers.Contains(l.Id)).ToList();
        Assert.Equal(PublicLineService.MaxResults, nearest.Count);
        Assert.Equal(fillers.Take(PublicLineService.MaxResults).Order(), returnedFillers.Select(l => l.Id).Order());
        Assert.All(returnedFillers, l => Assert.Equal([Direction.Outbound, Direction.Inbound], l.Directions.Select(d => d.Direction)));
        Assert.DoesNotContain(target.LineId, nearest.Select(l => l.Id));
        var found = Assert.Single(searched);
        Assert.Equal(target.LineId, found.Id);
        Assert.Equal([Direction.Outbound, Direction.Inbound], found.Directions.Select(d => d.Direction));
        Assert.InRange(found.Directions[0].DistanceM!.Value, 1490, 1510);
        Assert.InRange(found.Directions[1].DistanceM!.Value, 1590, 1610);
    }

    [Theory]
    [InlineData("%")]
    [InlineData("_")]
    [InlineData("\\")]
    [InlineData("'")]
    [InlineData("\"")]
    [InlineData("%_")]
    public async Task Search_WithLikeWildcardsOrQuotes_MatchesThemLiterally(string term)
    {
        var line = await database.CreateLineAsync(_ct, name: $"Ruta 50%_\\'\" {TestData.Unique(5)}");
        var plain = await database.CreateLineAsync(_ct, name: $"Ruta sin símbolos {TestData.Unique(5)}");
        var (longitude, latitude) = IsolatedOrigin();
        await database.InsertRouteAsync(line, "Outbound", "Published", 1, NorthwardWkt(longitude, latitude, 0), _ct);
        await database.InsertRouteAsync(plain, "Outbound", "Published", 1, NorthwardWkt(longitude, latitude, 0), _ct);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        var byText = await GetAsync<List<PublicLineSummaryResponse>>(client, "/public/lines?q=" + Uri.EscapeDataString(term));
        var nearby = await GetAsync<List<PublicLineSummaryResponse>>(
            client, Inv($"/public/lines?lat={latitude}&lng={longitude}&radiusM=200&q=") + Uri.EscapeDataString(term));

        foreach (var results in new[] { byText, nearby })
        {
            Assert.Contains(results, l => l.Id == line.LineId);
            Assert.DoesNotContain(results, l => l.Id == plain.LineId);
            Assert.All(results, l => Assert.Contains(term, l.Name, StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("?lat=-17.4")]
    [InlineData("?lng=-66.15")]
    [InlineData("?lat=-17.4&lng=-66.15&radiusM=2001")]
    [InlineData("?lat=-17.4&lng=-66.15&radiusM=0")]
    [InlineData("?lat=-95&lng=-66.15")]
    [InlineData("?lat=-17.4&lng=-200")]
    [InlineData("?q=%20%20")]
    [InlineData("?radiusM=500")]
    public async Task Find_WithoutLocationOrSearch_OrOutOfRange_Is400(string query)
    {
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var response = await client.GetAsync("/public/lines" + query, _ct);

        var problem = await response.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct);
        Assert.True(problem.TryGetProperty("errors", out _), problem.ToString());
    }

    [Fact]
    public async Task Detail_HasPublishedRoutesWithTheirIdAndLandmarks_AndNoFleetOrUserData()
    {
        var seeded = await database.SeedTenantAsync(_ct);
        var line = new TestLine(seeded.TenantId, seeded.LineId);
        var (longitude, latitude) = IsolatedOrigin();
        var route = await database.InsertRouteAsync(
            line, "Outbound", "Draft", 1, NorthwardWkt(longitude, latitude, 0), _ct,
            ("Plaza Principal", RouteTestData.PointWkt(longitude, latitude)));
        await database.ExecuteAsync(
            $"UPDATE routes SET status = 'Published', published_at = now(), published_by = '{seeded.UserId}' WHERE id = @id", route, _ct);
        await database.InsertRouteAsync(line, "Inbound", "Draft", 1, NorthwardWkt(longitude, latitude, 300), _ct, ("Borrador", RouteTestData.PointWkt(longitude, latitude)));
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var response = await client.GetAsync($"/public/lines/{line.LineId}", _ct);
        var json = await response.Content.ReadAsStringAsync(_ct);
        var detail = await response.ExpectAsync<PublicLineDetailResponse>(HttpStatusCode.OK, _ct);

        var published = Assert.Single(detail.Routes);
        Assert.Equal((route, Direction.Outbound, 1), (published.Id, published.Direction, published.Version));
        Assert.Equal("Plaza Principal", Assert.Single(published.Landmarks).Name);
        Assert.Equal(6, published.Geometry.Coordinates.Count);
        var privateValues = new List<string>
        {
            seeded.TenantId.ToString(), seeded.BusId.ToString(), seeded.OwnerId.ToString(), seeded.DriverId.ToString(),
            seeded.UserId.ToString(), "publishedBy", "tenantId", "status", "Borrador",
        };
        privateValues.Add((await database.AdminScalarAsync<string>("SELECT plate FROM buses WHERE id = @id", seeded.BusId, _ct))!);
        privateValues.Add((await database.AdminScalarAsync<string>("SELECT full_name FROM drivers WHERE id = @id", seeded.DriverId, _ct))!);
        privateValues.Add((await database.AdminScalarAsync<string>("SELECT full_name FROM owners WHERE id = @id", seeded.OwnerId, _ct))!);
        privateValues.Add((await database.AdminScalarAsync<string>("SELECT email FROM users WHERE id = @id", seeded.UserId, _ct))!);
        Assert.All(privateValues, value => Assert.DoesNotContain(value, json, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Detail_OfAnInactiveLineOrASuspendedCentral_Is404_AndALineWithoutPublishedRoutesHasNone()
    {
        var (longitude, latitude) = IsolatedOrigin();
        var inactive = await database.CreateLineAsync(_ct, lineActive: false);
        var suspended = await database.CreateLineAsync(_ct, tenantStatus: "Suspended");
        var draftOnly = await database.CreateLineAsync(_ct);
        foreach (var line in new[] { inactive, suspended })
        {
            await database.InsertRouteAsync(line, "Outbound", "Published", 1, NorthwardWkt(longitude, latitude, 0), _ct);
        }

        await database.InsertRouteAsync(draftOnly, "Outbound", "Draft", 1, NorthwardWkt(longitude, latitude, 0), _ct);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var inactiveResponse = await client.GetAsync($"/public/lines/{inactive.LineId}", _ct);
        using var suspendedResponse = await client.GetAsync($"/public/lines/{suspended.LineId}", _ct);
        using var missingResponse = await client.GetAsync($"/public/lines/{Guid.NewGuid()}", _ct);
        var withoutRoutes = await GetAsync<PublicLineDetailResponse>(client, $"/public/lines/{draftOnly.LineId}");

        Assert.Equal(HttpStatusCode.NotFound, inactiveResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, suspendedResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
        Assert.Empty(withoutRoutes.Routes);
    }

    [Fact]
    public async Task Detail_AndNearby_SupportConditionalRequestsAndPublicCaching()
    {
        var (longitude, latitude) = IsolatedOrigin();
        var line = await PublishedLineAsync(longitude, latitude, eastM: 0);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var detailPath = $"/public/lines/{line.LineId}";
        var nearbyPath = Inv($"/public/lines?lat={latitude}&lng={longitude}");

        using var first = await client.GetAsync(detailPath, _ct);
        var etag = first.Headers.ETag;
        using var notModified = await SendAsync(client, detailPath, etag!.ToString());
        using var changed = await SendAsync(client, detailPath, "W/\"otra-version\"");
        using var nearby = await client.GetAsync(nearbyPath, _ct);
        using var nearbyNotModified = await SendAsync(client, nearbyPath, nearby.Headers.ETag!.ToString());

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True(etag.IsWeak);
        Assert.Matches(EtagPattern(), etag.Tag);
        Assert.Equal("public, max-age=300", first.Headers.CacheControl!.ToString());
        Assert.Equal(HttpStatusCode.NotModified, notModified.StatusCode);
        Assert.Empty(await notModified.Content.ReadAsByteArrayAsync(_ct));
        Assert.Equal(etag, notModified.Headers.ETag);
        Assert.Equal("public, max-age=300", notModified.Headers.CacheControl!.ToString());
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(_ct), await changed.Content.ReadAsStringAsync(_ct));
        Assert.Equal("public, max-age=60", nearby.Headers.CacheControl!.ToString());
        Assert.Equal(HttpStatusCode.NotModified, nearbyNotModified.StatusCode);
        Assert.StartsWith("application/json", first.Content.Headers.ContentType!.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("br")]
    [InlineData("gzip")]
    public async Task Compression_AppliesOnlyToPublicEndpoints(string encoding)
    {
        var (longitude, latitude) = IsolatedOrigin();
        var line = await PublishedLineAsync(longitude, latitude, eastM: 0);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var publicResponse = await SendAsync(client, $"/public/lines/{line.LineId}", ifNoneMatch: null, encoding);
        using var openApi = await SendAsync(client, "/openapi/v1.json", ifNoneMatch: null, encoding);

        Assert.Equal(HttpStatusCode.OK, publicResponse.StatusCode);
        Assert.Equal([encoding], publicResponse.Content.Headers.ContentEncoding);
        Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
        Assert.Empty(openApi.Content.Headers.ContentEncoding);
    }

    [Fact]
    public async Task PublicEndpoints_HaveTheirOwnPerIpRateLimit()
    {
        await using var api = new IdentityApiFactory(database, settings: new Dictionary<string, string> { ["Public:PermitsPerMinute"] = "2" });
        using var client = api.CreateApiClient();

        using var first = await client.GetAsync("/public/lines?q=105", _ct);
        using var second = await client.GetAsync("/public/lines?q=105", _ct);
        using var third = await client.GetAsync("/public/lines?q=105", _ct);
        using var health = await client.GetAsync("/health", _ct);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.Equal("too-many-requests", (await third.ExpectProblemAsync(HttpStatusCode.TooManyRequests, _ct)).GetProperty("type").GetString());
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Fact]
    public async Task NearbyQuery_UsesTheGistIndexOnPublishedDisplayGeometry()
    {
        var (longitude, latitude) = IsolatedOrigin();
        await PublishedLineAsync(longitude, latitude, eastM: 0);
        var query = PublicDbContext.NearbyRoutesQuery(latitude, longitude, 800, PublicLineService.MaxResults);
        var arguments = query.GetArguments();
        var placeholders = Enumerable.Range(1, arguments.Length).Select(index => (object)$"${index}").ToArray();
        await using var connection = await database.OpenPublicConnectionAsync(_ct);
        await using (var disable = new NpgsqlCommand("SET enable_seqscan = off", connection))
        {
            await disable.ExecuteNonQueryAsync(_ct);
        }

        await using var explain = new NpgsqlCommand("EXPLAIN " + string.Format(System.Globalization.CultureInfo.InvariantCulture, query.Format, placeholders), connection);
        foreach (var argument in arguments)
        {
            explain.Parameters.Add(new NpgsqlParameter { Value = argument });
        }

        var plan = new List<string>();
        await using (var reader = await explain.ExecuteReaderAsync(_ct))
        {
            while (await reader.ReadAsync(_ct))
            {
                plan.Add(reader.GetString(0));
            }
        }

        var text = string.Join('\n', plan);
        Assert.Contains("Index Scan using ix_routes_display_geog_published on routes", text, StringComparison.Ordinal);
        Assert.Contains("Order By: ((display_geom)::geography <->", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Seq Scan on routes", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Detail_ListAndNearby_IncludeTheEndsOfEachPublishedRoute()
    {
        var (longitude, latitude) = IsolatedOrigin();
        var line = await database.CreateLineAsync(_ct);
        var start = RouteTestData.PointWkt(longitude, latitude);
        await database.InsertRouteWithLandmarksAsync(
            line, "Outbound", "Archived", 1, NorthwardWkt(longitude, latitude, 0), [("Antigua salida", start, 0), ("Antigua llegada", start, 1000)], _ct);
        await database.InsertRouteWithLandmarksAsync(
            line,
            "Outbound",
            "Published",
            2,
            NorthwardWkt(longitude, latitude, 0),
            [("La Cancha", start, 1000), ("Plaza Colón", start, 400), ("Zeta", start, 0), ("Cala Cala", start, 0), ("Alfa", start, 1000)],
            _ct);
        await database.InsertRouteAsync(line, "Inbound", "Published", 1, NorthwardWkt(longitude, latitude, 100), _ct);
        var code = await database.AdminScalarAsync<string>("SELECT code FROM lines WHERE id = @id", line.LineId, _ct);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        var detail = await GetAsync<PublicLineDetailResponse>(client, $"/public/lines/{line.LineId}");
        var nearby = await GetAsync<List<PublicLineSummaryResponse>>(client, Inv($"/public/lines?lat={latitude}&lng={longitude}&radiusM=300"));
        var byText = await GetAsync<List<PublicLineSummaryResponse>>(client, $"/public/lines?q={code}");

        Assert.Equal(
            [(Direction.Outbound, "Cala Cala", "La Cancha"), (Direction.Inbound, null, null)],
            detail.Routes.Select(r => (r.Direction, r.FromName, r.ToName)));
        PublicLineDirectionResponse[] expected = [new(Direction.Outbound, null, "La Cancha"), new(Direction.Inbound, null, null)];
        Assert.Equal(expected, byText.Single(l => l.Id == line.LineId).Directions);
        Assert.Equal(expected.Select(d => (d.Direction, d.ToName)), nearby.Single(l => l.Id == line.LineId).Directions.Select(d => (d.Direction, d.ToName)));
    }

    [Fact]
    public async Task Search_AlsoMatchesLandmarkNamesOfPublishedRoutes_WithoutDuplicates()
    {
        var (longitude, latitude) = IsolatedOrigin();
        var unique = TestData.Unique(6);
        var place = $"Mercado Calatayud {unique}";
        var start = RouteTestData.PointWkt(longitude, latitude);
        var both = await database.CreateLineAsync(_ct);
        await database.InsertRouteAsync(both, "Outbound", "Published", 1, NorthwardWkt(longitude, latitude, 0), _ct, (place, start), ("Otra parada", start));
        await database.InsertRouteAsync(both, "Inbound", "Published", 1, NorthwardWkt(longitude, latitude, 50), _ct, (place, start));
        var draftOnly = await database.CreateLineAsync(_ct);
        await database.InsertRouteAsync(draftOnly, "Outbound", "Published", 1, NorthwardWkt(longitude, latitude, 100), _ct);
        await database.InsertRouteAsync(draftOnly, "Inbound", "Draft", 1, NorthwardWkt(longitude, latitude, 150), _ct, (place, start));
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var term = Uri.EscapeDataString($"calatayud {unique.ToLowerInvariant()}");

        var byText = await GetAsync<List<PublicLineSummaryResponse>>(client, $"/public/lines?q={term}");
        var nearby = await GetAsync<List<PublicLineSummaryResponse>>(client, Inv($"/public/lines?lat={latitude}&lng={longitude}&radiusM=500&q=") + term);
        var wildcard = await GetAsync<List<PublicLineSummaryResponse>>(client, $"/public/lines?q={Uri.EscapeDataString("calatayud_" + unique)}");

        Assert.Equal([both.LineId], byText.Select(l => l.Id));
        Assert.Equal([both.LineId], nearby.Select(l => l.Id));
        Assert.Equal(2, byText[0].Directions.Count);
        Assert.Empty(wildcard);
    }

    [Fact]
    public async Task RouteEndsQuery_AsThePublicRole_UsesTheRouteAndLandmarkIndexes()
    {
        var (longitude, latitude) = IsolatedOrigin();
        var line = await PublishedLineAsync(longitude, latitude, eastM: 0);
        await using var services = database.CreateServices();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PublicDbContext>();

        var plan = await ExplainAsync(db, PublicRouteEnds.Query(db, [line.LineId, Guid.NewGuid()]));

        Assert.Equal(DatabaseRoles.Public, await CurrentUserAsync(db));
        Assert.True(Regex.IsMatch(plan, @"Index (Only )?Scan( Backward)? using (ix|ak)_routes_\w+ on routes|Bitmap Index Scan on (ix|ak)_routes_\w+"), plan);
        Assert.Contains("line_id = ANY", plan, StringComparison.Ordinal);
        Assert.Contains("ix_route_landmarks_route_id_progress_m", plan, StringComparison.Ordinal);
        Assert.False(plan.Contains("Seq Scan on routes", StringComparison.Ordinal), plan);
        Assert.False(plan.Contains("Seq Scan on route_landmarks", StringComparison.Ordinal), plan);
    }

    [Fact]
    public async Task LandmarkSearch_AsThePublicRole_ReachesLandmarksThroughTheRouteIndexes()
    {
        var (longitude, latitude) = IsolatedOrigin();
        await PublishedLineAsync(longitude, latitude, eastM: 0);
        await using var services = database.CreateServices();
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PublicDbContext>();

        var plan = await ExplainAsync(db, PublicLineSearch.Matching(db, "50%_cancha").Select(l => l.Id));

        Assert.True(Regex.IsMatch(plan, @"Index (Only )?Scan( Backward)? using (ix|ak|pk)_routes\w* on routes|Bitmap Index Scan on (ix|ak|pk)_routes\w*"), plan);
        Assert.True(Regex.IsMatch(plan, @"(Index|Bitmap Index) (Only )?Scan( using| on) ix_route_landmarks_route_id_progress_m"), plan);
        Assert.False(plan.Contains("Seq Scan on route_landmarks", StringComparison.Ordinal), plan);
        Assert.False(plan.Contains("Seq Scan on routes", StringComparison.Ordinal), plan);
    }

    private static (double Longitude, double Latitude) IsolatedOrigin() =>
        (-65.95 + (Random.Shared.NextDouble() * 0.25), -17.70 + (Random.Shared.NextDouble() * 0.35));

    private static int MinDistance(PublicLineSummaryResponse line) => line.Directions.Min(d => d.DistanceM!.Value);

    private static string NorthwardWkt(double longitude, double latitude, double eastM) =>
        RouteTestData.Wkt(RouteTestData.NorthwardLine(longitude + RouteTestData.OffsetLongitude(latitude, eastM), latitude, 1000));

    private static string Inv(FormattableString value) => FormattableString.Invariant(value);

    private async Task<TestLine> PublishedLineAsync(double longitude, double latitude, double eastM, double? inboundEastM = null)
    {
        var line = await database.CreateLineAsync(_ct);
        await database.InsertRouteAsync(
            line, "Outbound", "Published", 1, NorthwardWkt(longitude, latitude, eastM), _ct,
            ("Inicio", RouteTestData.PointWkt(longitude + RouteTestData.OffsetLongitude(latitude, eastM), latitude)));
        if (inboundEastM is { } inbound)
        {
            await database.InsertRouteAsync(line, "Inbound", "Published", 1, NorthwardWkt(longitude, latitude, inbound), _ct);
        }

        return line;
    }

    private async Task<string> ExplainAsync<T>(PublicDbContext db, IQueryable<T> query)
    {
        await db.Database.OpenConnectionAsync(_ct);
        await using (var disable = db.Database.GetDbConnection().CreateCommand())
        {
            disable.CommandText = "SET enable_seqscan = off";
            await disable.ExecuteNonQueryAsync(_ct);
        }

        await using var command = query.CreateDbCommand();
        command.CommandText = "EXPLAIN (COSTS OFF) " + command.CommandText;
        var plan = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(_ct))
        {
            while (await reader.ReadAsync(_ct))
            {
                plan.Add(reader.GetString(0));
            }
        }

        return string.Join('\n', plan);
    }

    private async Task<string?> CurrentUserAsync(PublicDbContext db)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT current_user";
        return (string?)await command.ExecuteScalarAsync(_ct);
    }

    private async Task<T> GetAsync<T>(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, _ct);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, string? ifNoneMatch, string? acceptEncoding = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (ifNoneMatch is not null)
        {
            request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(ifNoneMatch));
        }

        if (acceptEncoding is not null)
        {
            request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue(acceptEncoding));
        }

        return await client.SendAsync(request, _ct);
    }

    [GeneratedRegex("^\"[A-Za-z0-9_-]{43}\"$")]
    private static partial Regex EtagPattern();
}
