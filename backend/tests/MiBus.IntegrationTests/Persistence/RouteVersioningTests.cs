using MiBus.Application.Geography;
using MiBus.Infrastructure.Geography;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class RouteVersioningTests(PostgresFixture database)
{
    private const string UniqueViolation = "23505";
    private const string NotDraft = "55000";
    private const double Longitude = -66.17;
    private const double Latitude = -17.40;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    private static string Wkt => RouteTestData.Wkt(RouteTestData.NorthwardLine(Longitude, Latitude, 1200));

    [Fact]
    public async Task TwoPublishedRoutes_ForTheSameLineAndDirection_ViolateTheIndex()
    {
        var line = await database.CreateLineAsync(_ct);
        await database.InsertRouteAsync(line, "Outbound", "Published", 1, Wkt, _ct);
        await database.InsertRouteAsync(line, "Inbound", "Published", 1, Wkt, _ct);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => database.InsertRouteAsync(line, "Outbound", "Published", 2, Wkt, _ct));

        Assert.Equal(UniqueViolation, error.SqlState);
        Assert.Equal("ix_routes_line_id_direction_published", error.ConstraintName);
    }

    [Fact]
    public async Task TwoDrafts_ForTheSameLineAndDirection_ViolateTheIndex()
    {
        var line = await database.CreateLineAsync(_ct);
        await database.InsertRouteAsync(line, "Outbound", "Draft", 1, Wkt, _ct);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => database.InsertRouteAsync(line, "Outbound", "Draft", 2, Wkt, _ct));

        Assert.Equal(UniqueViolation, error.SqlState);
        Assert.Equal("ix_routes_line_id_direction_draft", error.ConstraintName);
    }

    [Fact]
    public async Task RepeatedVersion_ForTheSameLineAndDirection_ViolatesTheIndex()
    {
        var line = await database.CreateLineAsync(_ct);
        await database.InsertRouteAsync(line, "Outbound", "Archived", 1, Wkt, _ct);

        var error = await Assert.ThrowsAsync<PostgresException>(
            () => database.InsertRouteAsync(line, "Outbound", "Draft", 1, Wkt, _ct));

        Assert.Equal("ix_routes_line_id_direction_version", error.ConstraintName);
    }

    [Theory]
    [InlineData("Published", "UPDATE routes SET length_m = length_m + 1 WHERE id = @id")]
    [InlineData("Published", "UPDATE routes SET geom = ST_Reverse(geom) WHERE id = @id")]
    [InlineData("Published", "UPDATE routes SET status = 'Draft', published_at = NULL WHERE id = @id")]
    [InlineData("Published", "UPDATE routes SET status = 'Archived', version = 9 WHERE id = @id")]
    [InlineData("Published", "DELETE FROM routes WHERE id = @id")]
    [InlineData("Published", "UPDATE route_landmarks SET name = 'Otro' WHERE route_id = @id")]
    [InlineData("Published", "DELETE FROM route_landmarks WHERE route_id = @id")]
    [InlineData("Published", "INSERT INTO route_landmarks (id, tenant_id, route_id, name, geom, progress_m, created_at, updated_at) SELECT gen_random_uuid(), tenant_id, id, 'Nuevo', ST_StartPoint(geom), 0, now(), now() FROM routes WHERE id = @id")]
    [InlineData("Archived", "UPDATE routes SET status = 'Published' WHERE id = @id")]
    [InlineData("Archived", "UPDATE routes SET updated_at = now() WHERE id = @id")]
    [InlineData("Archived", "DELETE FROM routes WHERE id = @id")]
    [InlineData("Draft", "UPDATE routes SET status = 'Archived', published_at = now() WHERE id = @id")]
    public async Task Trigger_RejectsChangesToNonDrafts_EvenAsTheAppRoleOfTheSameCentral(string status, string sql)
    {
        var line = await database.CreateLineAsync(_ct);
        var route = await database.InsertRouteAsync(
            line, "Outbound", status, 1, Wkt, _ct, ("Plaza", RouteTestData.PointWkt(Longitude, Latitude)));
        await using var connection = await database.OpenAppConnectionAsync(line.TenantId, _ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", route);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal(NotDraft, error.SqlState);
    }

    [Fact]
    public async Task Trigger_AllowsArchivingAPublishedRoute_AndEditingOrDeletingDrafts()
    {
        var line = await database.CreateLineAsync(_ct);
        var published = await database.InsertRouteAsync(line, "Outbound", "Published", 1, Wkt, _ct);
        var draft = await database.InsertRouteAsync(
            line, "Outbound", "Draft", 2, Wkt, _ct, ("Plaza", RouteTestData.PointWkt(Longitude, Latitude)));
        await using var connection = await database.OpenAppConnectionAsync(line.TenantId, _ct);

        Assert.Equal(1, await ExecuteAsync(connection, "UPDATE routes SET status = 'Archived', updated_at = now() WHERE id = @id", published));
        Assert.Equal(1, await ExecuteAsync(connection, "UPDATE route_landmarks SET name = 'Plaza nueva' WHERE route_id = @id", draft));
        Assert.Equal(1, await ExecuteAsync(connection, "UPDATE routes SET length_m = length_m + 1 WHERE id = @id", draft));
        Assert.Equal(1, await ExecuteAsync(connection, "DELETE FROM routes WHERE id = @id", draft));
        Assert.Equal(0L, await database.AdminScalarAsync<long>("SELECT count(*) FROM route_landmarks WHERE route_id = @id", draft, _ct));
    }

    [Fact]
    public async Task AddingALandmarkWhileTheRouteIsBeingPublished_WaitsForThePublication_AndThenIsRejected()
    {
        var line = await database.CreateLineAsync(_ct);
        var route = await database.InsertRouteAsync(line, "Outbound", "Draft", 1, Wkt, _ct);
        await using var publisher = await database.OpenAppConnectionAsync(line.TenantId, _ct);
        await using var editor = await database.OpenAppConnectionAsync(line.TenantId, _ct);
        await using var publication = await publisher.BeginTransactionAsync(_ct);
        await using (var publish = new NpgsqlCommand(
            "UPDATE routes SET status = 'Published', published_at = now() WHERE id = @id", publisher, publication))
        {
            publish.Parameters.AddWithValue("id", route);
            Assert.Equal(1, await publish.ExecuteNonQueryAsync(_ct));
        }

        var insert = new NpgsqlCommand("""
            INSERT INTO route_landmarks (id, tenant_id, route_id, name, geom, progress_m, created_at, updated_at)
            VALUES (gen_random_uuid(), @tenant, @route, 'Tarde', ST_SetSRID(ST_MakePoint(-66.17, -17.40), 4326), 0, now(), now())
            """, editor);
        insert.Parameters.AddWithValue("tenant", line.TenantId);
        insert.Parameters.AddWithValue("route", route);
        var pending = insert.ExecuteNonQueryAsync(_ct);
        await database.WaitUntilBlockedAsync(editor.ProcessID, _ct);
        Assert.False(pending.IsCompleted);
        await publication.CommitAsync(_ct);

        var error = await Assert.ThrowsAsync<PostgresException>(() => pending);
        await insert.DisposeAsync();

        Assert.Equal(NotDraft, error.SqlState);
        Assert.Equal(0L, await database.AdminScalarAsync<long>("SELECT count(*) FROM route_landmarks WHERE route_id = @id", route, _ct));
    }

    [Fact]
    public async Task AppRole_RouteOfAnotherCentral_IsInvisibleAndCannotBeChanged()
    {
        var mine = await database.CreateLineAsync(_ct);
        var other = await database.CreateLineAsync(_ct);
        var foreign = await database.InsertRouteAsync(other, "Outbound", "Draft", 1, Wkt, _ct);
        await using var connection = await database.OpenAppConnectionAsync(mine.TenantId, _ct);

        Assert.Equal(0, await ExecuteAsync(connection, "UPDATE routes SET length_m = 1 WHERE id = @id", foreign));
        Assert.Equal(0, await ExecuteAsync(connection, "DELETE FROM routes WHERE id = @id", foreign));
        await using var insert = new NpgsqlCommand("""
            INSERT INTO routes (id, tenant_id, line_id, direction, version, status, geom, display_geom, length_m, created_at, updated_at)
            SELECT gen_random_uuid(), @tenant, @line, 'Inbound', 1, 'Draft', ST_GeomFromText(@wkt, 4326), ST_GeomFromText(@wkt, 4326), 1000, now(), now()
            """, connection);
        insert.Parameters.AddWithValue("tenant", other.TenantId);
        insert.Parameters.AddWithValue("line", other.LineId);
        insert.Parameters.AddWithValue("wkt", Wkt);
        var error = await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync(_ct));
        Assert.Equal("42501", error.SqlState);
    }

    [Theory]
    [InlineData(1200, 0)]
    [InlineData(25_000, 35)]
    [InlineData(90_000, -60)]
    public async Task CalculatedLength_MatchesPostgisInUtm19S(int lengthM, double bearingDegrees)
    {
        await using var services = database.CreateServices(configure: s => s.AddGeography());
        var calculator = services.GetRequiredService<IRouteGeometryCalculator>();
        var coordinates = Zigzag(-66.55, -17.75, lengthM, bearingDegrees);
        var line = GeoJsonGeometry.ToLineString(coordinates.Select(c => new Coordinate(c[0], c[1])));

        var measured = calculator.Measure(line).LengthM;
        await using var command = database.Admin.CreateCommand(
            "SELECT ST_Length(ST_Transform(ST_GeomFromText(@wkt, 4326), 32719))");
        command.Parameters.AddWithValue("wkt", RouteTestData.Wkt(coordinates));
        var postgis = (double)(await command.ExecuteScalarAsync(_ct))!;

        Assert.True(Math.Abs(measured - postgis) / postgis < 0.005, $"ProjNet {measured} m vs PostGIS {postgis:F1} m");
    }

    private static double[][] Zigzag(double longitude, double latitude, int lengthM, double bearingDegrees)
    {
        var points = new List<double[]> { new[] { longitude, latitude } };
        var bearing = bearingDegrees * Math.PI / 180;
        var stepM = 400.0;
        for (var walked = 0.0; walked < lengthM; walked += stepM)
        {
            var turn = points.Count % 2 == 0 ? 0.6 : -0.6;
            var (lng, lat) = (points[^1][0], points[^1][1]);
            var north = stepM * Math.Cos(bearing + turn);
            var east = stepM * Math.Sin(bearing + turn);
            points.Add([lng + RouteTestData.OffsetLongitude(lat, east), lat + north / RouteTestData.MetersPerDegreeLatitude]);
        }

        return [.. points];
    }

    private async Task<int> ExecuteAsync(NpgsqlConnection connection, string sql, Guid id)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteNonQueryAsync(_ct);
    }
}
