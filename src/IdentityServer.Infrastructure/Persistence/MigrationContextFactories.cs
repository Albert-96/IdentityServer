using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class CatalogMigrationContextFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<CatalogDbContext>()
            .UseSqlServer(MigrationConnection.Require("IDENTITYSERVER_CATALOG_TEST_CONNECTION"))
            .Options);
}

public sealed class TenantMigrationContextFactory : IDesignTimeDbContextFactory<TenantDbContext>
{
    public TenantDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(MigrationConnection.Require("IDENTITYSERVER_POOLED_TEST_CONNECTION"))
            .Options,
        new TenantBinding());
}

internal static class MigrationConnection
{
    public static string Require(string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Set {variable} to the disposable test database connection string.");
        }

        var connection = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(value);
        if (!connection.InitialCatalog.StartsWith("IdentityServer_U1_Test_", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("U1 migrations require a named disposable IdentityServer_U1_Test_ database.");
        }

        return value;
    }
}
