using System.Globalization;
using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class PublicFareRowLevelSecurityTests(PostgresFixture database)
{
    private const double Longitude = -66.25;
    private const double Latitude = -17.47;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task PublicRole_SeesOnlyPublishedFaresOfVisibleLines_AndOnlyTheZonesTheyUse()
    {
        var visible = await database.CreateLineAsync(_ct);
        var inactiveLine = await database.CreateLineAsync(_ct, tenantId: visible.TenantId, lineActive: false, code: "300");
        var suspended = await database.CreateLineAsync(_ct, tenantStatus: "Suspended");
        var used = await database.InsertZoneAsync(visible.TenantId, "Usada", FareTestData.Square(Longitude, Latitude, 800), _ct);
        var draftOnly = await database.InsertZoneAsync(visible.TenantId, "Solo borrador", FareTestData.Square(Longitude, Latitude, 800, eastM: 1000), _ct);
        var unused = await database.InsertZoneAsync(visible.TenantId, "Sin uso", FareTestData.Square(Longitude, Latitude, 800, eastM: 2000), _ct);
        var inactiveZone = await database.InsertZoneAsync(visible.TenantId, "De línea inactiva", FareTestData.Square(Longitude, Latitude, 800, eastM: 3000), _ct);
        var suspendedZone = await database.InsertZoneAsync(suspended.TenantId, "De central suspendida", FareTestData.Square(Longitude, Latitude, 800), _ct);

        var published = await database.InsertFareTableAsync(visible, "Published", 1, null, _ct, FareTestData.FullSegment(used, used, 300));
        var archived = await database.InsertFareTableAsync(visible, "Archived", 2, DateTimeOffset.UtcNow.AddDays(3), _ct, FareTestData.FullSegment(used, used, 350));
        var draft = await database.InsertFareTableAsync(visible, "Draft", 3, null, _ct, new TestFareRule(draftOnly, draftOnly, "General", 999));
        var ofInactiveLine = await database.InsertFareTableAsync(inactiveLine, "Published", 1, null, _ct, FareTestData.FullSegment(inactiveZone, inactiveZone, 300));
        var ofSuspended = await database.InsertFareTableAsync(suspended, "Published", 1, null, _ct, FareTestData.FullSegment(suspendedZone, suspendedZone, 300));

        await using var connection = await database.OpenPublicConnectionAsync(_ct);
        var tables = await IdsAsync(connection, "SELECT id FROM fare_tables");
        var categoryTables = await IdsAsync(connection, "SELECT fare_table_id FROM fare_categories");
        var ruleTables = await IdsAsync(connection, "SELECT fare_table_id FROM fare_rules");
        var zones = await IdsAsync(connection, "SELECT id FROM zones");

        Assert.Contains(published, tables);
        Assert.Contains(published, categoryTables);
        Assert.Contains(published, ruleTables);
        foreach (var hidden in new[] { archived, draft, ofInactiveLine, ofSuspended })
        {
            Assert.DoesNotContain(hidden, tables);
            Assert.DoesNotContain(hidden, categoryTables);
            Assert.DoesNotContain(hidden, ruleTables);
        }

        Assert.Contains(used, zones);
        foreach (var hidden in new[] { draftOnly, unused, inactiveZone, suspendedZone })
        {
            Assert.DoesNotContain(hidden, zones);
        }
    }

    [Theory]
    [InlineData("UPDATE fare_tables SET version = 99 WHERE line_id = @line")]
    [InlineData("DELETE FROM fare_rules")]
    [InlineData("UPDATE fare_rules SET amount_cents = 1")]
    [InlineData("DELETE FROM fare_categories")]
    [InlineData("UPDATE zones SET name = 'Cambiada'")]
    [InlineData("INSERT INTO zones (id, tenant_id, name, geom, status, created_at, updated_at) VALUES (gen_random_uuid(), @tenant, 'X', ST_GeomFromText('POLYGON((-66.2 -17.4, -66.19 -17.4, -66.19 -17.39, -66.2 -17.4))', 4326), 'Active', now(), now())")]
    public async Task PublicRole_Writes_AreDenied(string sql)
    {
        var line = await database.CreateLineAsync(_ct);
        var zone = await database.InsertZoneAsync(line.TenantId, "Zona", FareTestData.Square(Longitude, Latitude, 800), _ct);
        await database.InsertFareTableAsync(line, "Published", 1, null, _ct, FareTestData.FullSegment(zone, zone, 300));
        await using var connection = await database.OpenPublicConnectionAsync(_ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("tenant", line.TenantId);
        command.Parameters.AddWithValue("line", line.LineId);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal("42501", error.SqlState);
    }

    [Fact]
    public async Task ZonesAtQuery_UnderRls_FiltersByPrimaryKeyBeforeTheSpatialTest()
    {
        var line = await database.CreateLineAsync(_ct);
        var zone = await database.InsertZoneAsync(line.TenantId, "Zona", FareTestData.Square(Longitude, Latitude, 800), _ct);
        await database.InsertFareTableAsync(line, "Published", 1, null, _ct, FareTestData.FullSegment(zone, zone, 300));
        var query = PublicDbContext.ZonesAtQuery(Latitude + 0.001, Longitude + 0.001, [zone]);
        var arguments = query.GetArguments();
        var placeholders = Enumerable.Range(1, arguments.Length).Select(index => (object)$"${index}").ToArray();
        await using var connection = await database.OpenPublicConnectionAsync(_ct);
        await using (var disable = new NpgsqlCommand("SET enable_seqscan = off", connection))
        {
            await disable.ExecuteNonQueryAsync(_ct);
        }

        await using var explain = new NpgsqlCommand("EXPLAIN " + string.Format(CultureInfo.InvariantCulture, query.Format, placeholders), connection);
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
        Assert.Contains("pk_zones", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Seq Scan on zones", text, StringComparison.Ordinal);
    }

    private async Task<List<Guid>> IdsAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(_ct);
        var ids = new List<Guid>();
        while (await reader.ReadAsync(_ct))
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids;
    }
}
