using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

// The lock is catalog-wide and lives for the request or job scope, independent of host replica.
public sealed class TenantOperationLease(CatalogDbContext catalog) : IAsyncDisposable
{
    private SqlConnection? connection;
    private Guid tenant;
    private bool exclusiveLease;

    public async Task<bool> AcquireAsync(Guid tenantId, bool exclusive, CancellationToken cancellationToken)
    {
        if (connection is not null)
        {
            return tenant == tenantId && (!exclusive || exclusiveLease);
        }

        var settings = new SqlConnectionStringBuilder(catalog.Database.GetConnectionString()) { ConnectRetryCount = 0 };
        var lease = new SqlConnection(settings.ConnectionString);
        await using var command = lease.CreateCommand();
        command.CommandType = CommandType.StoredProcedure;
        command.CommandText = "sys.sp_getapplock";
        command.Parameters.AddWithValue("@Resource", Resource(tenantId));
        command.Parameters.AddWithValue("@LockMode", exclusive ? "Exclusive" : "Shared");
        command.Parameters.AddWithValue("@LockOwner", "Session");
        command.Parameters.AddWithValue("@LockTimeout", exclusive ? 5000 : 0);
        var result = command.Parameters.Add("@Result", SqlDbType.Int);
        result.Direction = ParameterDirection.ReturnValue;

        // Detach lifetime management from EF so write transactions can use their own connections.
        try
        {
            await lease.OpenAsync(cancellationToken);
            await command.ExecuteNonQueryAsync(cancellationToken);
            if (result.Value is int code && code >= 0)
            {
                tenant = tenantId;
                exclusiveLease = exclusive;
                connection = lease;
                return true;
            }
        }
        catch (Exception) when (connection is null)
        {
            // A cancelled request may have obtained the session lock before receiving the result.
            SqlConnection.ClearPool(lease);
            throw;
        }
        finally
        {
            if (connection != lease)
            {
                await lease.DisposeAsync();
            }
        }

        return false;
    }

    public async ValueTask DisposeAsync()
    {
        if (connection is { } lease)
        {
            connection = null;
            await using (lease)
            {
                try
                {
                    await using var release = lease.CreateCommand();
                    release.CommandType = CommandType.StoredProcedure;
                    release.CommandText = "sys.sp_releaseapplock";
                    release.CommandTimeout = 5;
                    release.Parameters.AddWithValue("@Resource", Resource(tenant));
                    release.Parameters.AddWithValue("@LockOwner", "Session");
                    var result = release.Parameters.Add("@Result", SqlDbType.Int);
                    result.Direction = ParameterDirection.ReturnValue;
                    await release.ExecuteNonQueryAsync();
                    if (result.Value is not int code || code < 0)
                    {
                        SqlConnection.ClearPool(lease);
                    }
                }
                catch (Exception error) when (error is SqlException or InvalidOperationException)
                {
                    SqlConnection.ClearPool(lease);
                }
            }
        }
    }

    public async Task<bool> IsHeldAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (connection is not { State: ConnectionState.Open } lease || tenant != tenantId)
        {
            return false;
        }

        await using var command = lease.CreateCommand();
        command.CommandTimeout = 5;
        command.CommandText = "SELECT APPLOCK_MODE(N'public', @resource, N'Session')";
        command.Parameters.AddWithValue("@resource", Resource(tenantId));
        return await command.ExecuteScalarAsync(cancellationToken) is "Shared" or "Exclusive";
    }

    private static string Resource(Guid id) => $"IdentityServer:tenant-admission:{id:D}";
}
