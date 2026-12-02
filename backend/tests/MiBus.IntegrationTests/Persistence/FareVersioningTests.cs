using MiBus.Infrastructure.Persistence;
using MiBus.IntegrationTests.Database;
using MiBus.IntegrationTests.Identity;
using Npgsql;

namespace MiBus.IntegrationTests.Persistence;

public sealed class FareVersioningTests(PostgresFixture database)
{
    private const string UniqueViolation = "23505";
    private const string CheckViolation = "23514";
    private const string NotDraft = "55000";
    private const double Longitude = -66.21;
    private const double Latitude = -17.45;

    private readonly CancellationToken _ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task TwoDrafts_ForTheSameLine_ViolateTheIndex_AndVersionsAreUniquePerLine()
    {
        var line = await database.CreateLineAsync(_ct);
        await database.InsertFareTableAsync(line, "Published", 1, null, _ct);
        await database.InsertFareTableAsync(line, "Published", 2, null, _ct);

        var version = await Assert.ThrowsAsync<PostgresException>(() => database.InsertFareTableAsync(line, "Published", 2, null, _ct));
        await database.InsertFareTableAsync(line, "Draft", 3, null, _ct);
        var draft = await Assert.ThrowsAsync<PostgresException>(() => database.InsertFareTableAsync(line, "Draft", 4, null, _ct));

        Assert.Equal((UniqueViolation, "ix_fare_tables_line_id_draft"), (draft.SqlState, draft.ConstraintName));
        Assert.Equal((UniqueViolation, "ix_fare_tables_line_id_version"), (version.SqlState, version.ConstraintName));
    }

    [Fact]
    public async Task Rules_AreStoredWithTheLowerZoneIdFirst_AndOncePerSegmentAndCategory()
    {
        var line = await database.CreateLineAsync(_ct);
        var (first, second) = await TwoZonesAsync(line);
        var table = await database.InsertFareTableAsync(line, "Draft", 1, null, _ct, new TestFareRule(first, second, "General", 300));

        var reversed = await Assert.ThrowsAsync<PostgresException>(() => InsertRuleAsync(line, table, second, first, "Student"));
        var repeated = await Assert.ThrowsAsync<PostgresException>(() => InsertRuleAsync(line, table, first, second, "General"));

        Assert.Equal((CheckViolation, "ck_fare_rules_symmetric"), (reversed.SqlState, reversed.ConstraintName));
        Assert.Equal((UniqueViolation, "ix_fare_rules_segment_category"), (repeated.SqlState, repeated.ConstraintName));
    }

    [Theory]
    [InlineData("Published", "UPDATE fare_tables SET effective_from = effective_from + interval '1 day' WHERE id = @id")]
    [InlineData("Published", "UPDATE fare_tables SET status = 'Draft', published_at = NULL WHERE id = @id")]
    [InlineData("Published", "UPDATE fare_tables SET status = 'Archived', version = 9 WHERE id = @id")]
    [InlineData("Published", "DELETE FROM fare_tables WHERE id = @id")]
    [InlineData("Published", "UPDATE fare_rules SET amount_cents = 1 WHERE fare_table_id = @id")]
    [InlineData("Published", "UPDATE fare_rules SET origin_zone_name = 'Otra', destination_zone_name = 'Otra' WHERE fare_table_id = @id")]
    [InlineData("Published", "DELETE FROM fare_rules WHERE fare_table_id = @id")]
    [InlineData("Published", "UPDATE fare_categories SET calculation = 'DiscountPercent', discount_percent = 10 WHERE fare_table_id = @id AND category = 'Student'")]
    [InlineData("Published", "DELETE FROM fare_categories WHERE fare_table_id = @id")]
    [InlineData("Published", "INSERT INTO fare_rules (id, tenant_id, fare_table_id, origin_zone_id, destination_zone_id, category, amount_cents, created_at, updated_at) SELECT gen_random_uuid(), tenant_id, fare_table_id, origin_zone_id, destination_zone_id, 'Senior', 100, now(), now() FROM fare_rules WHERE fare_table_id = @id AND category = 'General'")]
    [InlineData("Archived", "UPDATE fare_tables SET status = 'Published' WHERE id = @id")]
    [InlineData("Archived", "UPDATE fare_tables SET updated_at = now() WHERE id = @id")]
    [InlineData("Archived", "DELETE FROM fare_tables WHERE id = @id")]
    [InlineData("Draft", "UPDATE fare_tables SET status = 'Archived', published_at = now(), effective_from = now() WHERE id = @id")]
    [InlineData("Draft", "UPDATE fare_tables SET status = 'Published', published_at = now(), effective_from = now() - interval '1 day' WHERE id = @id")]
    [InlineData("Draft", "UPDATE fare_tables SET status = 'Published', published_at = now() WHERE id = @id")]
    [InlineData("Published", "UPDATE fare_tables SET status = 'Archived' WHERE id = @id")]
    public async Task Trigger_RejectsChangesToNonDrafts_EvenAsTheAppRoleOfTheSameCentral(string status, string sql)
    {
        var line = await database.CreateLineAsync(_ct);
        var (first, _) = await TwoZonesAsync(line);
        var table = await database.InsertFareTableAsync(line, status, 1, null, _ct, new TestFareRule(first, first, "General", 300));
        await using var connection = await database.OpenAppConnectionAsync(line.TenantId, _ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", table);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync(_ct));

        Assert.Equal(NotDraft, error.SqlState);
        Assert.StartsWith("fare_", error.TableName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Trigger_AllowsArchivingAPublishedTable_AndEditingOrDeletingDrafts()
    {
        var line = await database.CreateLineAsync(_ct);
        var (first, second) = await TwoZonesAsync(line);
        var published = await database.InsertFareTableAsync(line, "Published", 1, DateTimeOffset.UtcNow.AddDays(1), _ct);
        var draft = await database.InsertFareTableAsync(line, "Draft", 2, null, _ct, new TestFareRule(first, second, "General", 300));
        await using var connection = await database.OpenAppConnectionAsync(line.TenantId, _ct);

        Assert.Equal(1, await ExecuteAsync(connection, "UPDATE fare_tables SET status = 'Archived', updated_at = now() WHERE id = @id", published));
        Assert.Equal(1, await ExecuteAsync(connection, "UPDATE fare_rules SET amount_cents = 350 WHERE fare_table_id = @id", draft));
        Assert.Equal(1, await ExecuteAsync(connection, "UPDATE fare_categories SET calculation = 'DiscountPercent', discount_percent = 50 WHERE fare_table_id = @id AND category = 'Student'", draft));
        Assert.Equal(1, await ExecuteAsync(connection, "DELETE FROM fare_tables WHERE id = @id", draft));
        Assert.Equal(0L, await database.AdminScalarAsync<long>(
            "SELECT (SELECT count(*) FROM fare_rules WHERE fare_table_id = @id) + (SELECT count(*) FROM fare_categories WHERE fare_table_id = @id)", draft, _ct));
    }

    [Fact]
    public async Task AppRole_FareTablesAndZonesOfAnotherCentral_AreInvisibleAndCannotBeChanged()
    {
        var mine = await database.CreateLineAsync(_ct);
        var other = await database.CreateLineAsync(_ct);
        var (foreignZone, _) = await TwoZonesAsync(other);
        var foreign = await database.InsertFareTableAsync(other, "Draft", 1, null, _ct, new TestFareRule(foreignZone, foreignZone, "General", 300));
        await using var connection = await database.OpenAppConnectionAsync(mine.TenantId, _ct);

        Assert.Equal(0, await ExecuteAsync(connection, "UPDATE fare_tables SET version = 5 WHERE id = @id", foreign));
        Assert.Equal(0, await ExecuteAsync(connection, "DELETE FROM fare_rules WHERE fare_table_id = @id", foreign));
        Assert.Equal(0, await ExecuteAsync(connection, "UPDATE zones SET name = 'Robada' WHERE id = @id", foreignZone));
        await using var insert = new NpgsqlCommand("""
            INSERT INTO fare_rules (id, tenant_id, fare_table_id, origin_zone_id, destination_zone_id, category, amount_cents, created_at, updated_at)
            VALUES (gen_random_uuid(), @tenant, @table, @zone, @zone, 'Senior', 100, now(), now())
            """, connection);
        insert.Parameters.AddWithValue("tenant", other.TenantId);
        insert.Parameters.AddWithValue("table", foreign);
        insert.Parameters.AddWithValue("zone", foreignZone);
        var error = await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync(_ct));
        Assert.Contains(error.SqlState, new[] { "42501", NotDraft });
    }

    [Fact]
    public async Task AddingARuleWhileTheTableIsBeingPublished_WaitsForThePublication_AndThenIsRejected()
    {
        var line = await database.CreateLineAsync(_ct);
        var (first, second) = await TwoZonesAsync(line);
        var table = await database.InsertFareTableAsync(line, "Draft", 1, null, _ct, new TestFareRule(first, first, "General", 300));
        await using var publisher = await database.OpenAppConnectionAsync(line.TenantId, _ct);
        await using var editor = await database.OpenAppConnectionAsync(line.TenantId, _ct);
        await using var publication = await publisher.BeginTransactionAsync(_ct);
        await using (var publish = new NpgsqlCommand(
            "UPDATE fare_tables SET status = 'Published', published_at = now(), effective_from = now() WHERE id = @id", publisher, publication))
        {
            publish.Parameters.AddWithValue("id", table);
            Assert.Equal(1, await publish.ExecuteNonQueryAsync(_ct));
        }

        var insert = new NpgsqlCommand("""
            INSERT INTO fare_rules (id, tenant_id, fare_table_id, origin_zone_id, destination_zone_id, category, amount_cents, created_at, updated_at)
            VALUES (gen_random_uuid(), @tenant, @table, @origin, @destination, 'General', 450, now(), now())
            """, editor);
        insert.Parameters.AddWithValue("tenant", line.TenantId);
        insert.Parameters.AddWithValue("table", table);
        insert.Parameters.AddWithValue("origin", first);
        insert.Parameters.AddWithValue("destination", second);
        var pending = insert.ExecuteNonQueryAsync(_ct);
        await database.WaitUntilBlockedAsync(editor.ProcessID, _ct);
        Assert.False(pending.IsCompleted);
        await publication.CommitAsync(_ct);

        var error = await Assert.ThrowsAsync<PostgresException>(() => pending);
        await insert.DisposeAsync();

        Assert.Equal(NotDraft, error.SqlState);
        Assert.Equal(1L, await database.AdminScalarAsync<long>("SELECT count(*) FROM fare_rules WHERE fare_table_id = @id", table, _ct));
    }

    [Fact]
    public async Task ZoneTrigger_RejectsOverlapsAboveTheToleranceWithActiveZonesOfTheSameCentral()
    {
        var line = await database.CreateLineAsync(_ct);
        var other = await database.CreateLineAsync(_ct);
        await database.InsertZoneAsync(line.TenantId, "Base", FareTestData.Square(Longitude, Latitude, 1000), _ct);
        await database.InsertZoneAsync(line.TenantId, "Archivada", FareTestData.Square(Longitude, Latitude, 1000, eastM: 3000), _ct, status: "Archived");
        await using var connection = await database.OpenAppConnectionAsync(line.TenantId, _ct);

        var overlapping = await Assert.ThrowsAsync<PostgresException>(
            () => InsertZoneAsAppAsync(connection, line.TenantId, "Encima", FareTestData.Square(Longitude, Latitude, 1000, eastM: 500)));
        Assert.Equal(DatabaseErrorCodes.ZoneOverlap, overlapping.SqlState);
        Assert.Contains("«Base»", overlapping.MessageText, StringComparison.Ordinal);

        await InsertZoneAsAppAsync(connection, line.TenantId, "Vecina", FareTestData.Square(Longitude, Latitude, 1000, eastM: 1000));
        await InsertZoneAsAppAsync(connection, line.TenantId, "Borde", FareTestData.Square(Longitude, Latitude, 1000, northM: 999.5));
        await InsertZoneAsAppAsync(connection, line.TenantId, "Sobre la archivada", FareTestData.Square(Longitude, Latitude, 1000, eastM: 3000));
        await database.InsertZoneAsync(other.TenantId, "Otra central", FareTestData.Square(Longitude, Latitude, 1000), _ct);
        var moved = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
            connection,
            "UPDATE zones SET geom = ST_Translate(geom, -0.004, 0) WHERE name = 'Vecina' AND tenant_id = @id",
            line.TenantId));
        Assert.Equal(DatabaseErrorCodes.ZoneOverlap, moved.SqlState);
    }

    private async Task<(Guid First, Guid Second)> TwoZonesAsync(TestLine line)
    {
        var a = await database.InsertZoneAsync(line.TenantId, "Zona A", FareTestData.Square(Longitude, Latitude, 800), _ct);
        var b = await database.InsertZoneAsync(line.TenantId, "Zona B", FareTestData.Square(Longitude, Latitude, 800, eastM: 1000), _ct);
        return a.CompareTo(b) <= 0 ? (a, b) : (b, a);
    }

    private async Task InsertRuleAsync(TestLine line, Guid table, Guid origin, Guid destination, string category)
    {
        await using var command = database.Admin.CreateCommand("""
            INSERT INTO fare_rules (id, tenant_id, fare_table_id, origin_zone_id, destination_zone_id, category, amount_cents, created_at, updated_at)
            VALUES (gen_random_uuid(), @tenant, @table, @origin, @destination, @category, 100, now(), now())
            """);
        command.Parameters.AddWithValue("tenant", line.TenantId);
        command.Parameters.AddWithValue("table", table);
        command.Parameters.AddWithValue("origin", origin);
        command.Parameters.AddWithValue("destination", destination);
        command.Parameters.AddWithValue("category", category);
        await command.ExecuteNonQueryAsync(_ct);
    }

    private async Task InsertZoneAsAppAsync(NpgsqlConnection connection, Guid tenantId, string name, double[][] ring)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO zones (id, tenant_id, name, geom, status, created_at, updated_at)
            VALUES (gen_random_uuid(), @tenant, @name, ST_GeomFromText(@wkt, 4326), 'Active', now(), now())
            """, connection);
        command.Parameters.AddWithValue("tenant", tenantId);
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("wkt", FareTestData.PolygonWkt(ring));
        await command.ExecuteNonQueryAsync(_ct);
    }

    private async Task<int> ExecuteAsync(NpgsqlConnection connection, string sql, Guid id)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteNonQueryAsync(_ct);
    }
}
