using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Tenants;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IdentityServer.Host.U2;

internal sealed class AccountMaintenanceWorker(IServiceScopeFactory scopes, IOptions<AccountModuleOptions> options,
    TimeProvider clock, ILogger<AccountMaintenanceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Value.EnableCredentialWrites && !options.Value.CredentialWritesReady)
        {
            logger.LogWarning("Credential writes are disabled until readers and the password policy are ready.");
        }

        if (options.Value.PrivacyEnabled && !options.Value.PrivacyStorageReady)
        {
            logger.LogWarning("Account privacy operations are unavailable because private storage is not configured.");
        }

        if (!options.Value.PrivacyStorageReady && !options.Value.CredentialVersionReadersReady)
        {
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15), clock);
        do
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (Exception failure) when (failure is IOException or SqlException or DbUpdateException or UnauthorizedAccessException)
            {
                AccountDiagnostics.Cleanup("retry");
                logger.LogWarning("Account maintenance encountered an unavailable dependency.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task SweepAsync(CancellationToken cancellationToken)
    {
        await using var catalogScope = scopes.CreateAsyncScope();
        var catalog = catalogScope.ServiceProvider.GetRequiredService<CatalogDbContext>();
        Guid? cursor = null;
        while (!cancellationToken.IsCancellationRequested)
        {
            var tenants = await catalog.Tenants.AsNoTracking().Where(tenant => tenant.Status == TenantStatus.Active &&
                (cursor == null || tenant.TenantId.CompareTo(cursor.Value) > 0)).OrderBy(tenant => tenant.TenantId)
                .Select(tenant => tenant.TenantId).Take(50).ToArrayAsync(cancellationToken);
            if (tenants.Length == 0)
            {
                return;
            }

            foreach (var tenant in tenants)
            {
                await ProcessTenantAsync(tenant, cancellationToken);
            }

            cursor = tenants[^1];
        }
    }

    private async Task ProcessTenantAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (await services.GetRequiredService<TenantRoute>().BindActiveAsync(tenantId, cancellationToken) is null)
        {
            await RecoverQuarantinedErasureAsync(services, tenantId, cancellationToken);
            return;
        }

        if (options.Value.CredentialVersionReadersReady)
        {
            var recovery = services.GetRequiredService<IAccountProofStore>();
            var operations = await recovery.ReadPendingRevocationsAsync(tenantId, clock.GetUtcNow(), cancellationToken);
            foreach (var operation in operations)
            {
                await recovery.TryCompleteRevocationAsync(operation, clock.GetUtcNow(), TimeSpan.FromMinutes(1), cancellationToken);
            }
        }

        if (options.Value.PrivacyStorageReady)
        {
            var privacy = services.GetRequiredService<AccountPrivacy>();
            await privacy.CleanExpiredAsync(tenantId, cancellationToken);
            var interrupted = await privacy.ReadInterruptedAsync(tenantId, cancellationToken);
            foreach (var erasure in interrupted)
            {
                await privacy.RecoverInterruptedAsync(erasure, cancellationToken);
            }

            var pending = await services.GetRequiredService<IPrivacyStore>().ReadPendingAsync(tenantId, clock.GetUtcNow(), cancellationToken);
            var recoveredOwners = interrupted.Select(erasure => erasure.Owner).ToHashSet();
            foreach (var request in pending.Where(owner => !recoveredOwners.Contains(owner)))
            {
                await privacy.ProcessAsync(request, cancellationToken);
            }
        }
    }

    private static async Task RecoverQuarantinedErasureAsync(IServiceProvider services, Guid tenantId, CancellationToken cancellationToken)
    {
        var interrupted = await services.GetRequiredService<AccountRestoreAdmission>().ReadInterruptedAsync(tenantId, cancellationToken);
        if (interrupted.Count == 0)
        {
            return;
        }

        // This scoped route is only used by the worker for cryptographically verified erasure records.
        var maintenanceRoute = new TenantRoute(services.GetRequiredService<ITenantCatalog>(),
            services.GetRequiredService<IConfiguration>(), services.GetRequiredService<TenantBinding>());
        if (await maintenanceRoute.BindActiveAsync(tenantId, cancellationToken) is null)
        {
            return;
        }

        var privacy = services.GetRequiredService<AccountPrivacy>();
        foreach (var erasure in interrupted)
        {
            await privacy.RecoverInterruptedAsync(erasure, cancellationToken);
        }
    }
}
