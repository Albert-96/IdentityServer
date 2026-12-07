using IdentityServer.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.U2.IntegrationTests;

public sealed class AccountSqlFixture : IAsyncLifetime
{
    public const string InitialTenant = "20261122192706_InitialTenant";
    private readonly string connection = IsolatedConnection();

    public TenantDbContext Open(Guid tenantId)
    {
        var binding = new TenantBinding();
        binding.Bind(tenantId, connection);
        return new TenantDbContext(new DbContextOptionsBuilder<TenantDbContext>().UseSqlServer(connection).Options, binding);
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var database = Open(Guid.NewGuid());
        await database.Database.EnsureDeletedAsync();
    }

    private static string IsolatedConnection()
    {
        var setting = Environment.GetEnvironmentVariable("IDENTITYSERVER_POOLED_TEST_CONNECTION")
            ?? throw new InvalidOperationException("Configure the local disposable pooled test connection.");
        var connection = new SqlConnectionStringBuilder(setting);
        if (connection.DataSource is not ("localhost" or "127.0.0.1" or "."))
        {
            throw new InvalidOperationException("Account tests require disposable local SQL Server.");
        }

        connection.InitialCatalog = $"IdentityServer_U2_Test_Pooled_{Guid.NewGuid():N}";
        return connection.ConnectionString;
    }
}
