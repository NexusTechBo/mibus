using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using MiBus.Application.Public;
using MiBus.Domain.Fares;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;

namespace MiBus.IntegrationTests.Public;

public sealed class PublicFaresTests(PostgresFixture database)
{
    private const double Longitude = -66.05;
    private const double Latitude = -17.25;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Detail_HasTheCurrentAndScheduledFares_AndNoInternalData()
    {
        var seeded = await database.SeedTenantAsync(_ct);
        var fares = await FaresAsync(new TestLine(seeded.TenantId, seeded.LineId), seeded.UserId);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var response = await client.GetAsync($"/public/lines/{seeded.LineId}", _ct);
        var json = await response.Content.ReadAsStringAsync(_ct);
        var detail = await response.ExpectAsync<PublicLineDetailResponse>(HttpStatusCode.OK, _ct);

        var current = detail.Fares.Current!;
        Assert.Equal(1, current.Version);
        Assert.Equal(
            [PassengerCategory.General, PassengerCategory.Student, PassengerCategory.Senior],
            current.Categories.Select(c => c.Category));
        Assert.Equal(
            [("Alfa", "Alfa", 300, (int?)150, (int?)null), ("Alfa", "Beta", 450, 230, 400)],
            current.Segments.Select(s => (s.OriginZone.Name, s.DestinationZone.Name, s.Amounts.General, s.Amounts.Student, s.Amounts.Senior)));
        var scheduled = detail.Fares.Scheduled!;
        Assert.Equal(2, scheduled.Version);
        Assert.Equal(350, scheduled.Segments[0].Amounts.General);
        Assert.True(scheduled.EffectiveFrom > DateTimeOffset.UtcNow);

        var privateValues = new List<string>
        {
            seeded.TenantId.ToString(), seeded.UserId.ToString(), fares.CurrentId.ToString(), fares.DraftId.ToString(),
            "publishedBy", "tenantId", "status", "Borrador oculto", "updatedAt", "createdAt",
        };
        privateValues.Add((await database.AdminScalarAsync<string>("SELECT email FROM users WHERE id = @id", seeded.UserId, _ct))!);
        Assert.All(privateValues, value => Assert.DoesNotContain(value, json, StringComparison.OrdinalIgnoreCase));
        Assert.All(new[] { "999", "777" }, amount => Assert.DoesNotMatch($@"(?<=[:\[,]\s*){amount}(?=\s*[,\]}}])", json));
    }

    [Fact]
    public async Task Detail_WhenTheScheduledTimeArrives_ShowsItAsCurrent_AndALineWithoutFaresHasNone()
    {
        var line = await database.CreateLineAsync(_ct);
        var withoutFares = await database.CreateLineAsync(_ct);
        await FaresAsync(line);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        api.Clock.Advance(TimeSpan.FromDays(3));
        var later = await GetAsync<PublicLineDetailResponse>(client, $"/public/lines/{line.LineId}");
        var empty = await GetAsync<PublicLineDetailResponse>(client, $"/public/lines/{withoutFares.LineId}");

        Assert.Equal(2, later.Fares.Current!.Version);
        Assert.Null(later.Fares.Scheduled);
        Assert.Equal(new PublicLineFaresResponse(null, null), empty.Fares);
    }

    [Fact]
    public async Task FareQuote_SuggestsTheZonesAndTheSegment_InsideOutsideAndOnTheBorder()
    {
        var line = await database.CreateLineAsync(_ct);
        var fares = await FaresAsync(line);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (alfaLat, alfaLng) = Point(eastM: 500, northM: 500);
        var (betaLat, betaLng) = Point(eastM: 1500, northM: 500);
        var (outLat, outLng) = Point(eastM: 2600, northM: 500);
        var (borderLat, borderLng) = Point(eastM: 1000, northM: 500);
        var path = $"/public/lines/{line.LineId}/fare-quote";

        var fromAlfa = await GetAsync<PublicFareQuoteResponse>(client, Inv($"{path}?fromLat={alfaLat}&fromLng={alfaLng}"));
        var alfaToBeta = await GetAsync<PublicFareQuoteResponse>(client, Inv($"{path}?fromLat={alfaLat}&fromLng={alfaLng}&toLat={betaLat}&toLng={betaLng}"));
        var betaToAlfa = await GetAsync<PublicFareQuoteResponse>(client, Inv($"{path}?fromLat={betaLat}&fromLng={betaLng}&toLat={alfaLat}&toLng={alfaLng}"));
        var betaToBeta = await GetAsync<PublicFareQuoteResponse>(client, Inv($"{path}?fromLat={betaLat}&fromLng={betaLng}&toLat={betaLat}&toLng={betaLng}"));
        var outside = await GetAsync<PublicFareQuoteResponse>(client, Inv($"{path}?fromLat={outLat}&fromLng={outLng}"));
        var toOutside = await GetAsync<PublicFareQuoteResponse>(client, Inv($"{path}?fromLat={alfaLat}&fromLng={alfaLng}&toLat={outLat}&toLng={outLng}"));
        var border = await GetAsync<PublicFareQuoteResponse>(client, Inv($"{path}?fromLat={borderLat}&fromLng={borderLng}"));

        Assert.Equal((1, fares.Alfa), (fromAlfa.FareVersion, fromAlfa.OriginZone!.Id));
        Assert.Null(fromAlfa.Segment);
        Assert.Equal([("Alfa", "Alfa", 300), ("Alfa", "Beta", 450)], fromAlfa.Segments.Select(s => (s.OriginZone.Name, s.DestinationZone.Name, s.Amounts.General)));

        Assert.Equal((fares.Alfa, fares.Beta), (alfaToBeta.OriginZone!.Id, alfaToBeta.DestinationZone!.Id));
        Assert.Equal(new PublicFareAmountsResponse(450, 230, 400), alfaToBeta.Segment!.Amounts);
        Assert.Empty(alfaToBeta.Segments);
        Assert.Equal(("Beta", "Alfa"), (betaToAlfa.Segment!.OriginZone.Name, betaToAlfa.Segment.DestinationZone.Name));
        Assert.Equal(alfaToBeta.Segment.Amounts, betaToAlfa.Segment.Amounts);
        Assert.Equal(fares.Beta, betaToBeta.DestinationZone!.Id);
        Assert.Null(betaToBeta.Segment);

        Assert.Equal((1, (PublicZoneResponse?)null, (PublicZoneResponse?)null, (PublicFareSegmentResponse?)null), (outside.FareVersion, outside.OriginZone, outside.DestinationZone, outside.Segment));
        Assert.Empty(outside.Segments);
        Assert.Equal(fares.Alfa, toOutside.OriginZone!.Id);
        Assert.Null(toOutside.DestinationZone);
        Assert.Null(toOutside.Segment);
        Assert.Contains(border.OriginZone!.Id, new[] { fares.Alfa, fares.Beta });
        Assert.Equal(fares.Alfa.CompareTo(fares.Beta) < 0 ? fares.Alfa : fares.Beta, border.OriginZone.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?fromLat=-17.25")]
    [InlineData("?fromLng=-66.05")]
    [InlineData("?fromLat=-17.25&fromLng=-66.05&toLat=-17.26")]
    [InlineData("?fromLat=-95&fromLng=-66.05")]
    [InlineData("?fromLat=-17.25&fromLng=-66.05&toLat=-17.26&toLng=200")]
    public async Task FareQuote_WithoutOriginOrWithIncompleteDestination_Is400(string query)
    {
        var line = await database.CreateLineAsync(_ct);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();

        using var response = await client.GetAsync($"/public/lines/{line.LineId}/fare-quote{query}", _ct);

        Assert.True((await response.ExpectProblemAsync(HttpStatusCode.BadRequest, _ct)).TryGetProperty("errors", out _));
    }

    [Fact]
    public async Task FareQuote_OfAHiddenLine_Is404_AndOfALineWithoutFaresIsEmpty()
    {
        var inactive = await database.CreateLineAsync(_ct, lineActive: false);
        var suspended = await database.CreateLineAsync(_ct, tenantStatus: "Suspended");
        var withoutFares = await database.CreateLineAsync(_ct);
        await FaresAsync(inactive);
        await FaresAsync(suspended);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (lat, lng) = Point(500, 500);
        var query = Inv($"/fare-quote?fromLat={lat}&fromLng={lng}");

        using var inactiveResponse = await client.GetAsync($"/public/lines/{inactive.LineId}{query}", _ct);
        using var suspendedResponse = await client.GetAsync($"/public/lines/{suspended.LineId}{query}", _ct);
        var empty = await GetAsync<PublicFareQuoteResponse>(client, $"/public/lines/{withoutFares.LineId}{query}");

        Assert.Equal(HttpStatusCode.NotFound, inactiveResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, suspendedResponse.StatusCode);
        Assert.Null(empty.FareVersion);
        Assert.Null(empty.OriginZone);
        Assert.Empty(empty.Segments);
    }

    [Fact]
    public async Task DetailWithFares_AndFareQuote_SupportConditionalRequests()
    {
        var line = await database.CreateLineAsync(_ct);
        await FaresAsync(line);
        await using var api = new IdentityApiFactory(database);
        using var client = api.CreateApiClient();
        var (lat, lng) = Point(500, 500);
        var quotePath = Inv($"/public/lines/{line.LineId}/fare-quote?fromLat={lat}&fromLng={lng}");
        var detailPath = $"/public/lines/{line.LineId}";

        using var detail = await client.GetAsync(detailPath, _ct);
        using var detailNotModified = await SendAsync(client, detailPath, detail.Headers.ETag!.ToString());
        using var quote = await client.GetAsync(quotePath, _ct);
        using var quoteNotModified = await SendAsync(client, quotePath, quote.Headers.ETag!.ToString());
        api.Clock.Advance(TimeSpan.FromDays(3));
        using var afterChange = await SendAsync(client, detailPath, detail.Headers.ETag!.ToString());

        Assert.Equal(HttpStatusCode.NotModified, detailNotModified.StatusCode);
        Assert.Equal("public, max-age=300", detail.Headers.CacheControl!.ToString());
        Assert.Equal(HttpStatusCode.NotModified, quoteNotModified.StatusCode);
        Assert.Equal("public, max-age=60", quote.Headers.CacheControl!.ToString());
        Assert.Equal(HttpStatusCode.OK, afterChange.StatusCode);
        Assert.NotEqual(detail.Headers.ETag, afterChange.Headers.ETag);
    }

    private static (double Latitude, double Longitude) Point(double eastM, double northM) =>
        (Latitude + (northM / RouteTestData.MetersPerDegreeLatitude), Longitude + RouteTestData.OffsetLongitude(Latitude, eastM));

    private static string Inv(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);

    private async Task<(Guid Alfa, Guid Beta, Guid CurrentId, Guid DraftId)> FaresAsync(TestLine line, Guid? publishedBy = null)
    {
        var alfa = await database.InsertZoneAsync(line.TenantId, "Alfa", FareTestData.Square(Longitude, Latitude, 1000), _ct);
        var beta = await database.InsertZoneAsync(line.TenantId, "Beta", FareTestData.Square(Longitude, Latitude, 1000, eastM: 1000), _ct);
        var hidden = await database.InsertZoneAsync(line.TenantId, "Borrador oculto", FareTestData.Square(Longitude, Latitude, 1000, eastM: 5000), _ct);
        var current = await database.InsertFareTableAsync(
            line, "Published", 1, DateTimeOffset.UtcNow.AddDays(-1), publishedBy, _ct,
            [.. FareTestData.FullSegment(alfa, alfa, 300, 150), .. FareTestData.FullSegment(beta, alfa, 450, 230, 400)]);
        await database.InsertFareTableAsync(
            line, "Published", 2, DateTimeOffset.UtcNow.AddDays(2), publishedBy, _ct,
            [.. FareTestData.FullSegment(alfa, alfa, 350, 180), .. FareTestData.FullSegment(alfa, beta, 450, 230, 400)]);
        await database.InsertFareTableAsync(
            line, "Archived", 3, DateTimeOffset.UtcNow.AddDays(1), _ct, FareTestData.FullSegment(alfa, alfa, 777));
        var draft = await database.InsertFareTableAsync(
            line, "Draft", 4, null, _ct, new TestFareRule(hidden, hidden, "General", 999));
        return (alfa, beta, current, draft);
    }

    private async Task<T> GetAsync<T>(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, _ct);
        return await response.ExpectAsync<T>(HttpStatusCode.OK, _ct);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, string ifNoneMatch)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(ifNoneMatch));
        return await client.SendAsync(request, _ct);
    }
}
