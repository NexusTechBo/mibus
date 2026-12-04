using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MiBus.Infrastructure.Persistence;

public sealed class PostgresReadinessProbe([FromKeyedServices(MiBusDataSources.AppKey)] NpgsqlDataSource dataSource)
{
    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        await using var command = dataSource.CreateCommand("SELECT 1");
        await command.ExecuteScalarAsync(cancellationToken);
    }
}
