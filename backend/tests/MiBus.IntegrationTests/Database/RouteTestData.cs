using System.Globalization;
using System.Text;
using MiBus.IntegrationTests.Identity;
using Npgsql;

namespace MiBus.IntegrationTests.Database;

internal sealed record TestLine(Guid TenantId, Guid LineId);

internal static class RouteTestData
{
    public const double MetersPerDegreeLatitude = 111_320;

    public static double[][] NorthwardLine(double longitude, double latitude, double lengthM, double stepM = 200)
    {
        var steps = (int)Math.Ceiling(lengthM / stepM);
        return [.. Enumerable.Range(0, steps + 1)
            .Select(step => new[] { longitude, latitude + Math.Min(step * stepM, lengthM) / MetersPerDegreeLatitude })];
    }

    public static double OffsetLongitude(double latitude, double eastM) =>
        eastM / (MetersPerDegreeLatitude * Math.Cos(latitude * Math.PI / 180));

    public static string Wkt(double[][] coordinates) =>
        "LINESTRING(" + string.Join(", ", coordinates.Select(c => string.Create(CultureInfo.InvariantCulture, $"{c[0]} {c[1]}"))) + ")";

    public static string PointWkt(double longitude, double latitude) =>
        string.Create(CultureInfo.InvariantCulture, $"POINT({longitude} {latitude})");

    public static async Task<TestLine> CreateLineAsync(
        this PostgresFixture database,
        CancellationToken cancellationToken,
        Guid? tenantId = null,
        string tenantStatus = "Active",
        bool lineActive = true,
        string code = "105",
        string? name = null)
    {
        var line = new TestLine(tenantId ?? Guid.CreateVersion7(), Guid.CreateVersion7());
        var suffix = TestData.Unique();
        var sql = new StringBuilder();
        if (tenantId is null)
        {
            sql.Append("""
                INSERT INTO tenants (id, name, slug, status, created_at, updated_at)
                VALUES (@tenant, 'Central ' || @suffix, 'central-' || lower(@suffix), @tenant_status, now(), now());
                """);
        }

        sql.Append("""
            INSERT INTO lines (id, tenant_id, code, name, color, active, created_at, updated_at)
            VALUES (@line, @tenant, @code, coalesce(@name, 'Línea ' || @suffix), '#1E88E5', @active, now(), now());
            """);
        await using var command = database.Admin.CreateCommand(sql.ToString());
        command.Parameters.AddWithValue("tenant", line.TenantId);
        command.Parameters.AddWithValue("line", line.LineId);
        command.Parameters.AddWithValue("suffix", suffix);
        command.Parameters.AddWithValue("tenant_status", tenantStatus);
        command.Parameters.AddWithValue("active", lineActive);
        command.Parameters.AddWithValue("code", code + suffix[..3]);
        command.Parameters.Add(new NpgsqlParameter("name", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)name ?? DBNull.Value });
        await command.ExecuteNonQueryAsync(cancellationToken);
        return line;
    }

    public static Task<Guid> InsertRouteAsync(
        this PostgresFixture database,
        TestLine line,
        string direction,
        string status,
        int version,
        string lineWkt,
        CancellationToken cancellationToken,
        params (string Name, string PointWkt)[] landmarks) =>
        database.InsertRouteWithLandmarksAsync(
            line, direction, status, version, lineWkt, [.. landmarks.Select(l => (l.Name, l.PointWkt, 0))], cancellationToken);

    public static async Task<Guid> InsertRouteWithLandmarksAsync(
        this PostgresFixture database,
        TestLine line,
        string direction,
        string status,
        int version,
        string lineWkt,
        IReadOnlyList<(string Name, string PointWkt, int ProgressM)> landmarks,
        CancellationToken cancellationToken)
    {
        var id = Guid.CreateVersion7();
        await using (var insert = database.Admin.CreateCommand("""
            INSERT INTO routes (id, tenant_id, line_id, direction, version, status, geom, display_geom, length_m, created_at, updated_at)
            VALUES (@id, @tenant, @line, @direction, @version, 'Draft', ST_GeomFromText(@wkt, 4326), ST_GeomFromText(@wkt, 4326),
                    greatest(1, round(ST_Length(ST_Transform(ST_GeomFromText(@wkt, 4326), 32719)))::int), now(), now())
            """))
        {
            insert.Parameters.AddWithValue("id", id);
            insert.Parameters.AddWithValue("tenant", line.TenantId);
            insert.Parameters.AddWithValue("line", line.LineId);
            insert.Parameters.AddWithValue("direction", direction);
            insert.Parameters.AddWithValue("version", version);
            insert.Parameters.AddWithValue("wkt", lineWkt);
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var (name, pointWkt, progressM) in landmarks)
        {
            await using var landmark = database.Admin.CreateCommand("""
                INSERT INTO route_landmarks (id, tenant_id, route_id, name, geom, progress_m, created_at, updated_at)
                VALUES (gen_random_uuid(), @tenant, @route, @name, ST_GeomFromText(@wkt, 4326), @progress, now(), now())
                """);
            landmark.Parameters.AddWithValue("progress", progressM);
            landmark.Parameters.AddWithValue("tenant", line.TenantId);
            landmark.Parameters.AddWithValue("route", id);
            landmark.Parameters.AddWithValue("name", name);
            landmark.Parameters.AddWithValue("wkt", pointWkt);
            await landmark.ExecuteNonQueryAsync(cancellationToken);
        }

        if (status is "Published" or "Archived")
        {
            await database.ExecuteAsync("UPDATE routes SET status = 'Published', published_at = now() WHERE id = @id", id, cancellationToken);
        }

        if (status == "Archived")
        {
            await database.ExecuteAsync("UPDATE routes SET status = 'Archived' WHERE id = @id", id, cancellationToken);
        }

        return id;
    }
}
