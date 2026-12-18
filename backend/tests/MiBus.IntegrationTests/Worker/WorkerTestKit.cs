using System.Net;
using System.Net.Sockets;
using MiBus.Application.Alerts;
using MiBus.Application.Shifts;
using MiBus.Application.Tenancy;
using MiBus.IntegrationTests.Database;
using MiBus.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.IntegrationTests.Worker;

internal static class WorkerTestKit
{
    public static ServiceProvider CreateWorker(
        this PostgresFixture database,
        TimeProvider clock,
        string keyPrefix,
        IReadOnlyDictionary<string, string?>? settings = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:App"] = database.AppConnectionString,
            ["ConnectionStrings:Platform"] = database.PlatformConnectionString,
            ["ConnectionStrings:Public"] = database.PublicConnectionString,
            ["ConnectionStrings:Redis"] = RedisFixture.Current.ConnectionString,
            ["Redis:KeyPrefix"] = keyPrefix,
        };
        foreach (var (key, value) in settings ?? new Dictionary<string, string?>())
        {
            values[key] = value;
        }

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        services.AddLogging();
        services.AddSingleton(clock);
        services.AddMiBusWorker(withSchedules: false);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public static string UnreachableRedis()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return $"127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}{RedisFixture.ClientOptions}";
    }

    public static async Task<T> InTenantAsync<T>(this IServiceProvider worker, Guid tenantId, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = worker.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantContextOverride>().Override(tenantId);
        return await work(scope.ServiceProvider);
    }

    public static Task<ShiftAutoCloseSummary> AutoCloseAsync(this IServiceProvider worker, Guid tenantId, CancellationToken cancellationToken) =>
        worker.InTenantAsync(tenantId, services => services.GetRequiredService<ShiftAutoCloser>().RunAsync(cancellationToken));

    public static Task<TripDistanceSummary> MeasureTripsAsync(this IServiceProvider worker, Guid tenantId, CancellationToken cancellationToken) =>
        worker.InTenantAsync(tenantId, services => services.GetRequiredService<TripDistanceService>().RunAsync(cancellationToken));

    public static Task<AlertDetectionSummary> DetectAlertsAsync(this IServiceProvider worker, Guid tenantId, CancellationToken cancellationToken) =>
        worker.InTenantAsync(tenantId, services => services.GetRequiredService<AlertDetector>().RunAsync(cancellationToken));

    public static async Task<long> CountPositionsAsync(this PostgresFixture database, string where, Guid id, CancellationToken cancellationToken) =>
        await database.AdminScalarAsync<long>($"SELECT count(*) FROM positions WHERE {where}", id, cancellationToken);

    public static async Task<long> WaitForPositionsAsync(
        this PostgresFixture database,
        string where,
        Guid id,
        long expected,
        CancellationToken cancellationToken,
        int seconds = 20)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (true)
        {
            var count = await database.CountPositionsAsync(where, id, cancellationToken);
            if (count >= expected || DateTime.UtcNow > deadline)
            {
                return count;
            }

            await Task.Delay(200, cancellationToken);
        }
    }

    public static async Task<List<T>> AdminListAsync<T>(
        this PostgresFixture database,
        string sql,
        Guid id,
        Func<NpgsqlDataReader, T> read,
        CancellationToken cancellationToken)
    {
        await using var command = database.Admin.CreateCommand(sql);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<T>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(read(reader));
        }

        return rows;
    }
}
