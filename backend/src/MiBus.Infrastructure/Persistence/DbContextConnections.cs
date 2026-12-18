using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MiBus.Infrastructure.Persistence;

internal static class DbContextConnections
{
    public static async Task<T> WithConnectionAsync<T>(
        this DbContext db,
        Func<NpgsqlConnection, Task<T>> query,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(query);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened)
        {
            await db.Database.OpenConnectionAsync(cancellationToken);
        }

        try
        {
            return await query(connection);
        }
        finally
        {
            if (opened)
            {
                await db.Database.CloseConnectionAsync();
            }
        }
    }
}
