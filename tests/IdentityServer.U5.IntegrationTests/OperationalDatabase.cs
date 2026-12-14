using IdentityServer.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.U5.IntegrationTests;

internal sealed class OperationalDatabase(string variable, string role) : IAsyncDisposable
{
    internal string ConnectionString { get; } = BuildConnection(variable, role);

    internal CatalogDbContext Catalog() =>
        new(new DbContextOptionsBuilder<CatalogDbContext>().UseSqlServer(ConnectionString).Options);

    internal TenantDbContext Tenant(Guid tenant)
    {
        var binding = new TenantBinding();
        binding.Bind(tenant, ConnectionString);
        return new(new DbContextOptionsBuilder<TenantDbContext>().UseSqlServer(ConnectionString).Options, binding);
    }

    public async ValueTask DisposeAsync()
    {
        await using var database = Catalog();
        await database.Database.EnsureDeletedAsync();
    }

    private static string BuildConnection(string variable, string role)
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(variable)
            ?? throw new InvalidOperationException($"Configure {variable} for disposable SQL tests."));
        if (connection.DataSource is not ("localhost" or "127.0.0.1" or "."))
        {
            throw new InvalidOperationException("Operational fixtures require a local SQL Server.");
        }

        connection.InitialCatalog = $"IdentityServer_U5_Test_{role}_{Guid.NewGuid():N}";
        return connection.ConnectionString;
    }
}
