using IdentityServer.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IdentityServer.U1.IntegrationTests;

public sealed class SqlFixture : IAsyncLifetime
{
    private const string CatalogVariable = "IDENTITYSERVER_CATALOG_TEST_CONNECTION";
    private const string PooledVariable = "IDENTITYSERVER_POOLED_TEST_CONNECTION";
    private ServiceProvider? services;
    private string catalogConnection = "";
    private string pooledConnection = "";

    public async Task InitializeAsync()
    {
        var suffix = Guid.NewGuid().ToString("N");
        catalogConnection = IsolatedConnection(CatalogVariable, $"IdentityServer_U1_Test_Catalog_{suffix}");
        pooledConnection = IsolatedConnection(PooledVariable, $"IdentityServer_U1_Test_Pooled_{suffix}");

        var settings = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Catalog"] = catalogConnection })
            .Build();
        var collection = new ServiceCollection();
        collection.AddSingleton<IConfiguration>(settings);
        collection.AddLogging();
        collection.AddOptions();
        collection.AddIdentityServerPersistence();
        services = collection.BuildServiceProvider(validateScopes: true);

        await using var scope = OpenScope(Guid.NewGuid());
        await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<TenantDbContext>().Database.MigrateAsync();
    }

    public AsyncServiceScope OpenScope(Guid tenantId)
    {
        ArgumentNullException.ThrowIfNull(services);
        var scope = services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<TenantBinding>().Bind(tenantId, pooledConnection);
        return scope;
    }

    public async Task DisposeAsync()
    {
        if (services is null)
        {
            return;
        }

        await using (var scope = OpenScope(Guid.NewGuid()))
        {
            await scope.ServiceProvider.GetRequiredService<TenantDbContext>().Database.EnsureDeletedAsync();
            await scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Database.EnsureDeletedAsync();
        }

        await services.DisposeAsync();
    }

    private static string IsolatedConnection(string variable, string fixtureDatabase)
    {
        var value = Environment.GetEnvironmentVariable(variable)
            ?? throw new InvalidOperationException($"Set {variable} to a local SQL Server test connection.");
        var connection = new SqlConnectionStringBuilder(value)
        {
            InitialCatalog = fixtureDatabase,
        };

        if (connection.DataSource is not ("localhost" or "127.0.0.1" or "."))
        {
            throw new InvalidOperationException("The U1 SQL tests require a local disposable database.");
        }

        return connection.ConnectionString;
    }
}
