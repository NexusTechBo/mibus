using MiBus.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.IntegrationTests.Database;

internal sealed record SeededTenant(Guid TenantId, Guid LineId, Guid OwnerId, Guid BusId, Guid DriverId, Guid UserId)
{
    public Guid IdIn(string table) => table switch
    {
        "tenants" => TenantId,
        "lines" => LineId,
        "owners" => OwnerId,
        "buses" => BusId,
        "drivers" => DriverId,
        "users" => UserId,
        _ => throw new ArgumentOutOfRangeException(nameof(table), table, null),
    };
}

internal static class TestData
{
    public static string Unique(int length = 9) => Guid.NewGuid().ToString("N")[..length].ToUpperInvariant();

    public static async Task<SeededTenant> SeedTenantAsync(this PostgresFixture database, CancellationToken cancellationToken)
    {
        var seeded = new SeededTenant(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        var suffix = Unique();

        await using var command = database.Admin.CreateCommand("""
            INSERT INTO tenants (id, name, slug, status, created_at, updated_at)
            VALUES (@tenant, 'Central ' || @suffix, 'central-' || lower(@suffix), 'Active', now(), now());
            INSERT INTO lines (id, tenant_id, code, name, color, active, created_at, updated_at)
            VALUES (@line, @tenant, '105', 'Cala Cala - La Cancha', '#1E88E5', true, now(), now());
            INSERT INTO owners (id, tenant_id, full_name, ci, phone, created_at, updated_at)
            VALUES (@owner, @tenant, 'Propietario ' || @suffix, 'O' || @suffix, NULL, now(), now());
            INSERT INTO buses (id, tenant_id, line_id, owner_id, plate, internal_number, vehicle_type, capacity, status, created_at, updated_at)
            VALUES (@bus, @tenant, @line, @owner, 'P' || @suffix, '12A', 'Micro', 30, 'Active', now(), now());
            INSERT INTO drivers (id, tenant_id, full_name, ci, phone, license_number, license_category, license_expires_on,
                pin_hash, status, failed_login_count, security_stamp, created_at, updated_at)
            VALUES (@driver, @tenant, 'Chofer ' || @suffix, 'D' || @suffix, '70000000', 'L' || @suffix, 'C', '2030-01-01',
                'hash', 'Active', 0, 'stamp', now(), now());
            INSERT INTO users (id, tenant_id, email, full_name, password_hash, must_change_password, role, status,
                failed_login_count, security_stamp, created_at, updated_at)
            VALUES (@user, @tenant, 'u' || lower(@suffix) || '@test.bo', 'Usuario ' || @suffix, 'hash', true, 'TenantAdmin', 'Active',
                0, 'stamp', now(), now());
            """);
        command.Parameters.AddWithValue("tenant", seeded.TenantId);
        command.Parameters.AddWithValue("line", seeded.LineId);
        command.Parameters.AddWithValue("owner", seeded.OwnerId);
        command.Parameters.AddWithValue("bus", seeded.BusId);
        command.Parameters.AddWithValue("driver", seeded.DriverId);
        command.Parameters.AddWithValue("user", seeded.UserId);
        command.Parameters.AddWithValue("suffix", suffix);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return seeded;
    }

    public static AsyncServiceScope CreateTenantScope(this IServiceProvider services, Guid? tenantId)
    {
        var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TestTenantContext>().TenantId = tenantId;
        return scope;
    }

    public static MiBusDbContext AppDb(this AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<MiBusDbContext>();

    public static async Task WaitUntilBlockedAsync(this PostgresFixture database, int processId, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            await using var command = database.Admin.CreateCommand("SELECT cardinality(pg_blocking_pids(@pid)) > 0");
            command.Parameters.AddWithValue("pid", processId);
            if ((bool)(await command.ExecuteScalarAsync(cancellationToken))!)
            {
                return;
            }

            await Task.Delay(25, cancellationToken);
        }

        throw new TimeoutException($"La conexión {processId} nunca quedó esperando un bloqueo.");
    }

    public static async Task<T?> AdminScalarAsync<T>(this PostgresFixture database, string sql, Guid id, CancellationToken cancellationToken)
    {
        await using var command = database.Admin.CreateCommand(sql);
        command.Parameters.AddWithValue("id", id);
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return value is null or DBNull ? default : (T)value;
    }

    public static async Task<int> AdminExecuteAsync(this PostgresFixture database, string sql, Guid id, CancellationToken cancellationToken)
    {
        await using var command = database.Admin.CreateCommand(sql);
        command.Parameters.AddWithValue("id", id);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public static async Task<List<(Guid Id, Guid? TenantId)>> ReadIdsAsync(
        NpgsqlConnection connection,
        string table,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand($"SELECT id, tenant_id FROM {table}", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<(Guid, Guid?)>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add((reader.GetGuid(0), reader.IsDBNull(1) ? null : reader.GetGuid(1)));
        }

        return rows;
    }
}
