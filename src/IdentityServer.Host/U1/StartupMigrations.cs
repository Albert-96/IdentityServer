using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Host.U1;

internal static class StartupMigrations
{
    public static async Task ApplyPendingMigrationsAsync(this WebApplication app)
    {
        var cancellationToken = app.Lifetime.ApplicationStopping;
        await using var scope = app.Services.CreateAsyncScope();
        var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        await MigrateAsync(catalog, "Catalog", app.Logger, cancellationToken);

        var tenantRoutes = await catalog.Tenants
            .Select(tenant => tenant.ConnectionReference)
            .Distinct()
            .ToListAsync(cancellationToken);

        foreach (var route in tenantRoutes.Prepend("Pooled").Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var connection = app.Configuration.GetConnectionString(route);
            if (string.IsNullOrWhiteSpace(connection))
            {
                throw new InvalidOperationException($"Configure ConnectionStrings:{route} to run startup migrations.");
            }

            // Schema migrations run without a request or tenant binding.
            var options = new DbContextOptionsBuilder<TenantDbContext>().UseSqlServer(connection).Options;
            await using var tenantDatabase = new TenantDbContext(options, new TenantBinding());
            await MigrateAsync(tenantDatabase, route, app.Logger, cancellationToken);
        }
    }

    private static async Task MigrateAsync(DbContext context, string database, ILogger logger,
        CancellationToken cancellationToken)
    {
        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken)).ToArray();
        if (pending.Length == 0)
        {
            logger.LogInformation("No pending migrations for {Database}.", database);
            return;
        }

        logger.LogInformation("Applying {Count} pending migrations for {Database}.", pending.Length, database);
        await context.Database.MigrateAsync(cancellationToken);
    }
}
