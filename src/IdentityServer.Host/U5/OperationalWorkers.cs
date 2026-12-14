using System.Diagnostics;
using IdentityServer.Domain.Tenants;
using IdentityServer.Infrastructure.Audit;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Host.U5;

internal sealed class AuditSpoolWorker(IServiceScopeFactory scopes, AuditIncidentReporter incidents,
    AuditDeliveryOptions options) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            using var activity = TelemetrySignals.Start("audit.delivery");
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                if (options.ConnectionString is { Length: > 0 } connection)
                {
                    scope.ServiceProvider.GetRequiredService<CatalogDbContext>().Database.SetConnectionString(connection);
                }

                await scope.ServiceProvider.GetRequiredService<AuditSpoolDelivery>().DispatchAsync(stoppingToken);
            }
            catch (Exception error) when (error is SqlException or DbUpdateException or TimeoutException)
            {
                incidents.Report(Guid.Empty, "worker-storage-unavailable");
            }
        }
    }
}

internal sealed class PruningWorker(IServiceScopeFactory scopes, TimeProvider clock,
    ILoggerFactory loggers) : BackgroundService
{
    private readonly ILogger logger = loggers.CreateLogger("IdentityServer.Diagnostics.Tier3");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            using var activity = TelemetrySignals.Start("authorization.prune");
            var run = Guid.NewGuid();
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var catalog = scope.ServiceProvider.GetRequiredService<CatalogDbContext>();
                var targets = await catalog.Tenants.AsNoTracking().Where(row => row.Status == TenantStatus.Active)
                    .OrderBy(row => row.TenantId).Select(row => row.TenantId).ToListAsync(stoppingToken);
                foreach (var target in targets)
                {
                    await PruneTenantAsync(run, target, stoppingToken);
                }
            }
            catch (Exception error) when (error is SqlException or DbUpdateException or TimeoutException)
            {
                logger.LogWarning("Prune run {RunId} reported {Outcome}.", run, "catalog_unavailable");
            }
        }
    }

    private async Task PruneTenantAsync(Guid run, Guid target, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var services = scope.ServiceProvider;
            if (await services.GetRequiredService<TenantRoute>().BindActiveAsync(target, cancellationToken) is { } tenant)
            {
                var result = await services.GetRequiredService<AuthorizationPruner>()
                    .PruneAsync(tenant, clock.GetUtcNow().AddHours(-1), 100, cancellationToken);
                logger.LogInformation("Prune run {RunId} tenant {TargetId} {Outcome} {Tokens} {Authorizations}.",
                    run, target, result.Completed ? "completed" : "deferred", result.Tokens, result.Authorizations);
            }
        }
        catch (Exception error) when (error is SqlException or DbUpdateException or TimeoutException)
        {
            logger.LogWarning("Prune run {RunId} tenant {TargetId} reported {Outcome}.", run, target, "target_unavailable");
        }
    }
}
