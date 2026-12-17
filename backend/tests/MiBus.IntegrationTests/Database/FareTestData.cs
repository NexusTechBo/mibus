using System.Globalization;
using System.Text.Json;
using MiBus.IntegrationTests.Administration;
using MiBus.IntegrationTests.Identity;
using Npgsql;

namespace MiBus.IntegrationTests.Database;

internal sealed record TestFareRule(Guid OriginZoneId, Guid DestinationZoneId, string Category, int? AmountCents);

internal static class FareTestData
{
    public static double[][] Square(double longitude, double latitude, double sizeM, double eastM = 0, double northM = 0)
    {
        var west = longitude + RouteTestData.OffsetLongitude(latitude, eastM);
        var south = latitude + (northM / RouteTestData.MetersPerDegreeLatitude);
        var east = west + RouteTestData.OffsetLongitude(latitude, sizeM);
        var north = south + (sizeM / RouteTestData.MetersPerDegreeLatitude);
        return [[west, south], [east, south], [east, north], [west, north], [west, south]];
    }

    public static string PolygonWkt(double[][] ring) =>
        "POLYGON((" + string.Join(", ", ring.Select(c => string.Create(CultureInfo.InvariantCulture, $"{c[0]} {c[1]}"))) + "))";

    public static object PolygonBody(double[][] ring) => new { type = "Polygon", coordinates = new[] { ring } };

    public static async Task<Guid> InsertZoneAsync(
        this PostgresFixture database,
        Guid tenantId,
        string name,
        double[][] ring,
        CancellationToken cancellationToken,
        string status = "Active")
    {
        var id = Guid.CreateVersion7();
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO zones (id, tenant_id, name, geom, status, created_at, updated_at)
            VALUES (@id, @tenant, @name, ST_GeomFromText(@wkt, 4326), @status, now(), now())
            """);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("wkt", PolygonWkt(ring));
        command.Parameters.AddWithValue("status", status);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return id;
    }

    public static Task<Guid> InsertFareTableAsync(
        this PostgresFixture database,
        TestLine line,
        string status,
        int version,
        DateTimeOffset? effectiveFrom,
        CancellationToken cancellationToken,
        params TestFareRule[] rules) =>
        database.InsertFareTableAsync(line, status, version, effectiveFrom, publishedBy: null, cancellationToken, rules);

    public static async Task<Guid> InsertFareTableAsync(
        this PostgresFixture database,
        TestLine line,
        string status,
        int version,
        DateTimeOffset? effectiveFrom,
        Guid? publishedBy,
        CancellationToken cancellationToken,
        params TestFareRule[] rules)
    {
        var id = Guid.CreateVersion7();
        await using (var insert = database.Admin.CreateCommand("""
            INSERT INTO fare_tables (id, tenant_id, line_id, version, status, effective_from, created_at, updated_at)
            VALUES (@id, @tenant, @line, @version, 'Draft', @effective_from, now(), now());
            INSERT INTO fare_categories (id, tenant_id, fare_table_id, category, calculation, discount_percent, created_at, updated_at)
            SELECT gen_random_uuid(), @tenant, @id, c, 'FixedAmount', NULL, now(), now()
            FROM unnest(ARRAY['General', 'Student', 'Senior']) AS c;
            """))
        {
            insert.Parameters.AddWithValue("id", id);
            insert.Parameters.AddWithValue("tenant", line.TenantId);
            insert.Parameters.AddWithValue("line", line.LineId);
            insert.Parameters.AddWithValue("version", version);
            insert.Parameters.Add(new NpgsqlParameter("effective_from", NpgsqlTypes.NpgsqlDbType.TimestampTz)
            {
                Value = (object?)effectiveFrom?.UtcDateTime ?? DBNull.Value,
            });
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var rule in rules)
        {
            var (origin, destination) = rule.OriginZoneId.CompareTo(rule.DestinationZoneId) <= 0
                ? (rule.OriginZoneId, rule.DestinationZoneId)
                : (rule.DestinationZoneId, rule.OriginZoneId);
            await using var command = database.Admin.CreateCommand("""
                INSERT INTO fare_rules (id, tenant_id, fare_table_id, origin_zone_id, destination_zone_id, origin_zone_name,
                    destination_zone_name, category, amount_cents, created_at, updated_at)
                SELECT gen_random_uuid(), @tenant, @table, @origin, @destination, o.name, d.name, @category, @amount, now(), now()
                FROM zones o, zones d WHERE o.id = @origin AND d.id = @destination
                """);
            command.Parameters.AddWithValue("tenant", line.TenantId);
            command.Parameters.AddWithValue("table", id);
            command.Parameters.AddWithValue("origin", origin);
            command.Parameters.AddWithValue("destination", destination);
            command.Parameters.AddWithValue("category", rule.Category);
            command.Parameters.Add(new NpgsqlParameter("amount", NpgsqlTypes.NpgsqlDbType.Integer) { Value = (object?)rule.AmountCents ?? DBNull.Value });
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        if (status is "Published" or "Archived")
        {
            await using var connection = await database.Admin.OpenConnectionAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using var publish = new NpgsqlCommand("""
                SET LOCAL session_replication_role = replica;
                UPDATE fare_tables SET status = 'Published', published_at = now(), published_by = @published_by,
                    effective_from = coalesce(effective_from, now())
                WHERE id = @id;
                UPDATE fare_tables SET status = 'Archived' WHERE id = @id AND @archive;
                """, connection, transaction);
            publish.Parameters.AddWithValue("id", id);
            publish.Parameters.AddWithValue("archive", status == "Archived");
            publish.Parameters.Add(new NpgsqlParameter("published_by", NpgsqlTypes.NpgsqlDbType.Uuid) { Value = (object?)publishedBy ?? DBNull.Value });
            await publish.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return id;
    }

    public static TestFareRule[] FullSegment(Guid origin, Guid destination, int general, int? student = null, int? senior = null) =>
    [
        new(origin, destination, "General", general),
        new(origin, destination, "Student", student),
        new(origin, destination, "Senior", senior),
    ];

    public static async Task<uint> FareRowVersionAsync(
        this HttpClient client,
        Guid fareTableId,
        SignedInUser actor,
        CancellationToken cancellationToken,
        uint? whenUnreadable = null)
    {
        using var response = await client.GetAsAsync($"/admin/fares/{fareTableId}", actor, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return whenUnreadable ?? throw new InvalidOperationException(
                $"No se pudo leer la tarifa {fareTableId}: respondió {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return document.RootElement.GetProperty("rowVersion").GetUInt32();
    }

    public static async Task<HttpResponseMessage> PutFareAsync(
        this HttpClient client,
        Guid fareTableId,
        SignedInUser actor,
        CancellationToken cancellationToken,
        object body)
    {
        var json = JsonSerializer.SerializeToNode(body, body.GetType())!.AsObject();
        json["rowVersion"] = await client.FareRowVersionAsync(fareTableId, actor, cancellationToken);
        return await client.PutAsAsync($"/admin/fares/{fareTableId}", actor, cancellationToken, json);
    }

    public static async Task<HttpResponseMessage> PublishFareAsync(
        this HttpClient client,
        Guid fareTableId,
        SignedInUser actor,
        CancellationToken cancellationToken) =>
        await client.PostAsAsync(
            $"/admin/fares/{fareTableId}/publish",
            actor,
            cancellationToken,
            new { rowVersion = await client.FareRowVersionAsync(fareTableId, actor, cancellationToken) });

    public static async Task<HttpResponseMessage> DeleteFareAsync(
        this HttpClient client,
        Guid fareTableId,
        SignedInUser actor,
        CancellationToken cancellationToken) =>
        await client.DeleteAsAsync(
            $"/admin/fares/{fareTableId}?rowVersion={await client.FareRowVersionAsync(fareTableId, actor, cancellationToken)}",
            actor,
            cancellationToken);
}
