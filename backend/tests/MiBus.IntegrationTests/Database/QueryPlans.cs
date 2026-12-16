using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using Npgsql;

namespace MiBus.IntegrationTests.Database;

internal static partial class QueryPlans
{
    public const string NoSeqScan = "enable_seqscan = off";
    public const string NoSort = "enable_sort = off";

    public static readonly Guid BallastTenantId = Guid.Parse("00000000-0000-0000-00ba-000000000001");

    public static readonly Guid UserBallastTenantId = Guid.Parse("00000000-0000-0000-00ba-000000000002");

    private const int BallastLines = 300;

    private const int BallastUsers = 2000;

    private static readonly SemaphoreSlim BallastLock = new(1, 1);

    private static readonly string[] RouteTables = ["tenants", "lines", "routes", "route_landmarks"];

    public static async Task PrepareRoutePlansAsync(this PostgresFixture database, CancellationToken cancellationToken)
    {
        await database.EnsureRouteBallastAsync(cancellationToken);
        await database.AnalyzeAsync(cancellationToken, RouteTables);
    }

    public static async Task PrepareUserPlansAsync(this PostgresFixture database, CancellationToken cancellationToken)
    {
        await BallastLock.WaitAsync(cancellationToken);
        try
        {
            await using var seed = database.Admin.CreateCommand($"""
                INSERT INTO tenants (id, name, slug, status, created_at, updated_at)
                VALUES (@tenant, 'Central de lastre de usuarios', 'central-lastre-usuarios', 'Suspended', now(), now())
                ON CONFLICT (id) DO NOTHING;
                INSERT INTO users (id, tenant_id, email, full_name, password_hash, must_change_password, role, status,
                    failed_login_count, security_stamp, created_at, updated_at)
                SELECT gen_random_uuid(), @tenant, 'lastre' || g || '@lastre-usuarios.bo', 'Lastre ' || g, 'x', false,
                    CASE WHEN g % 10 = 0 THEN 'TenantAdmin' ELSE 'TenantOperator' END,
                    CASE WHEN g % 3 = 0 THEN 'Disabled' ELSE 'Active' END, 0, 'lastre', now(), now()
                FROM generate_series(1, {BallastUsers}) AS g
                ON CONFLICT DO NOTHING;
                """);
            seed.Parameters.AddWithValue("tenant", UserBallastTenantId);
            seed.CommandTimeout = 120;
            await seed.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            BallastLock.Release();
        }

        await database.AnalyzeAsync(cancellationToken, "tenants", "users");
    }

    public static async Task AnalyzeAsync(this PostgresFixture database, CancellationToken cancellationToken, params string[] tables)
    {
        await using var command = database.Admin.CreateCommand("ANALYZE " + string.Join(", ", tables));
        command.CommandTimeout = 120;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<string> ExplainAsync(DbCommand query, CancellationToken cancellationToken, params string[] settings)
    {
        ArgumentNullException.ThrowIfNull(query);
        foreach (var setting in settings)
        {
            await using var set = query.Connection!.CreateCommand();
            set.CommandText = "SET " + setting;
            await set.ExecuteNonQueryAsync(cancellationToken);
        }

        query.CommandText = "EXPLAIN (COSTS OFF) " + query.CommandText;
        var plan = new List<string>();
        await using var reader = await query.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            plan.Add(reader.GetString(0));
        }

        return string.Join('\n', plan);
    }

    public static NpgsqlCommand Command(NpgsqlConnection connection, FormattableString query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var arguments = query.GetArguments();
        var placeholders = Enumerable.Range(1, arguments.Length).Select(index => (object)$"${index}").ToArray();
        var command = new NpgsqlCommand(string.Format(CultureInfo.InvariantCulture, query.Format, placeholders), connection);
        foreach (var argument in arguments)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = argument });
        }

        return command;
    }

    public static void AssertIndexAccess(string plan, string table, params string[] indexes)
    {
        AssertNoSeqScanOn(plan, table);
        var used = IndexAccess().Matches(plan)
            .Select(match => (Index: match.Groups["index"].Success ? match.Groups["index"].Value : match.Groups["bitmap"].Value, Table: match.Groups["table"].Value))
            .Where(access => access.Table.Length == 0 || access.Table == table)
            .Select(access => access.Index)
            .ToHashSet(StringComparer.Ordinal);
        Assert.True(indexes.Any(used.Contains), $"Se esperaba un acceso a {table} por {string.Join(" o ", indexes)}:\n{plan}");
    }

    public static void AssertNoSeqScanOn(string plan, string table) =>
        Assert.False(SeqScanOn(table).IsMatch(plan), $"Seq Scan sobre {table}:\n{plan}");

    private static Regex SeqScanOn(string table) => new($@"Seq Scan on {Regex.Escape(table)}\b", RegexOptions.CultureInvariant);

    private static async Task EnsureRouteBallastAsync(this PostgresFixture database, CancellationToken cancellationToken)
    {
        await BallastLock.WaitAsync(cancellationToken);
        try
        {
            await using var exists = database.Admin.CreateCommand("SELECT EXISTS (SELECT 1 FROM tenants WHERE id = @id)");
            exists.Parameters.AddWithValue("id", BallastTenantId);
            if ((bool)(await exists.ExecuteScalarAsync(cancellationToken))!)
            {
                return;
            }

            await using var seed = database.Admin.CreateCommand($"""
                BEGIN;
                INSERT INTO tenants (id, name, slug, status, created_at, updated_at)
                VALUES (@tenant, 'Central de lastre', 'central-lastre', 'Suspended', now(), now());
                CREATE TEMP TABLE ballast_lines ON COMMIT DROP AS
                    SELECT gen_random_uuid() AS id, g FROM generate_series(1, {BallastLines}) AS g;
                INSERT INTO lines (id, tenant_id, code, name, color, active, created_at, updated_at)
                SELECT id, @tenant, 'L' || g, 'Lastre ' || g, '#000000', true, now(), now() FROM ballast_lines;
                CREATE TEMP TABLE ballast_routes ON COMMIT DROP AS
                    SELECT gen_random_uuid() AS id, l.id AS line_id, l.g, v.direction, v.version, v.final
                    FROM ballast_lines AS l
                    CROSS JOIN (VALUES ('Outbound', 1, 'Archived'), ('Outbound', 2, 'Published'),
                                       ('Inbound', 1, 'Published'), ('Inbound', 2, 'Draft')) AS v(direction, version, final);
                {BallastStage("Archived")}
                UPDATE routes SET status = 'Published', published_at = now() WHERE id IN (SELECT id FROM ballast_routes WHERE final = 'Archived');
                UPDATE routes SET status = 'Archived' WHERE id IN (SELECT id FROM ballast_routes WHERE final = 'Archived');
                {BallastStage("Published")}
                UPDATE routes SET status = 'Published', published_at = now() WHERE id IN (SELECT id FROM ballast_routes WHERE final = 'Published');
                {BallastStage("Draft")}
                COMMIT;
                """);
            seed.Parameters.AddWithValue("tenant", BallastTenantId);
            seed.CommandTimeout = 120;
            await seed.ExecuteNonQueryAsync(cancellationToken);
        }
        finally
        {
            BallastLock.Release();
        }
    }

    private static string BallastStage(string final) => $"""
        INSERT INTO routes (id, tenant_id, line_id, direction, version, status, geom, display_geom, length_m, created_at, updated_at)
        SELECT id, @tenant, line_id, direction, version, 'Draft', path, path, 1000, now(), now()
        FROM (SELECT r.*, ST_SetSRID(ST_MakeLine(ST_MakePoint(-60 - g * 0.001, -10), ST_MakePoint(-60 - g * 0.001, -10.01)), 4326) AS path
              FROM ballast_routes AS r WHERE final = '{final}') AS r;
        INSERT INTO route_landmarks (id, tenant_id, route_id, name, geom, progress_m, created_at, updated_at)
        SELECT gen_random_uuid(), @tenant, r.id, 'Parada ' || p, ST_SetSRID(ST_MakePoint(-60, -10), 4326), p * 250, now(), now()
        FROM ballast_routes AS r CROSS JOIN generate_series(0, 4) AS p WHERE final = '{final}';
        """;

    [GeneratedRegex(@"(?:Index (?:Only )?Scan(?: Backward)? using (?<index>\w+) on (?<table>\w+))|(?:Bitmap Index Scan on (?<bitmap>\w+))", RegexOptions.CultureInvariant)]
    private static partial Regex IndexAccess();
}
