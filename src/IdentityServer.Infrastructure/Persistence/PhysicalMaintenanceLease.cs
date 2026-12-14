using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

/// <summary>A database-scoped maintenance lock held on the connection that will execute the work.</summary>
public sealed class PhysicalMaintenanceLease : IAsyncDisposable
{
    private const string Resource = "IdentityServer:physical-maintenance";
    private readonly DbContext database;

    private PhysicalMaintenanceLease(DbContext database) => this.database = database;

    public static async Task<PhysicalMaintenanceLease?> TryAcquireAsync(DbContext database,
        CancellationToken cancellationToken)
    {
        var current = (SqlConnection)database.Database.GetDbConnection();
        if (current.State != ConnectionState.Closed)
        {
            throw new InvalidOperationException("The maintenance lease requires a dedicated database connection.");
        }

        // Session recovery can restore the connection without restoring its application lock.
        current.ConnectionString = new SqlConnectionStringBuilder(current.ConnectionString) { ConnectRetryCount = 0 }
            .ConnectionString;
        await database.Database.OpenConnectionAsync(cancellationToken);
        try
        {
            if (await ExecuteAsync(current, acquire: true, cancellationToken) >= 0)
            {
                return new PhysicalMaintenanceLease(database);
            }
        }
        catch
        {
            SqlConnection.ClearPool(current);
            await database.Database.CloseConnectionAsync();
            throw;
        }

        await database.Database.CloseConnectionAsync();
        return null;
    }

    public async ValueTask DisposeAsync()
    {
        var current = (SqlConnection)database.Database.GetDbConnection();
        try
        {
            if (current.State != ConnectionState.Open ||
                await ExecuteAsync(current, acquire: false, CancellationToken.None) < 0)
            {
                SqlConnection.ClearPool(current);
            }
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException)
        {
            SqlConnection.ClearPool(current);
        }
        finally
        {
            await database.Database.CloseConnectionAsync();
        }
    }

    private static async Task<int> ExecuteAsync(SqlConnection connection, bool acquire, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandTimeout = 5;
        command.CommandText = acquire ? "sys.sp_getapplock" : "sys.sp_releaseapplock";
        command.Parameters.AddWithValue("@Resource", Resource);
        command.Parameters.AddWithValue("@LockOwner", "Session");
        if (acquire)
        {
            command.Parameters.AddWithValue("@LockMode", "Exclusive");
            command.Parameters.AddWithValue("@LockTimeout", 0);
        }

        var result = command.Parameters.Add("@Result", SqlDbType.Int);
        result.Direction = ParameterDirection.ReturnValue;
        await command.ExecuteNonQueryAsync(cancellationToken);
        return result.Value is int code ? code : -1;
    }
}
