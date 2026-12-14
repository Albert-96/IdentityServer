using System.Data;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Tenants;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class TenantMoveStore(
    CatalogDbContext catalog,
    TenantOperationLease lease,
    IConfiguration configuration,
    TimeProvider clock)
{
    public async Task<bool> SetSuspensionAsync(Guid tenantId, Guid operationId, bool suspended, AdministrativeActor actor,
        CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty || !await lease.AcquireAsync(tenantId, true, cancellationToken))
        {
            return false;
        }

        var tenant = await catalog.Tenants.SingleOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken);
        if (tenant is null || tenant.Status is not (TenantStatus.Active or TenantStatus.Suspended))
        {
            return false;
        }

        var eventId = AccountProofProtection.StableIdentity(operationId, suspended ? "tenant-suspend" : "tenant-reactivate");
        var status = suspended ? TenantStatus.Suspended : TenantStatus.Active;
        if (await catalog.AdministrativeAudit.AnyAsync(row => row.TenantId == tenantId && row.EventId == eventId, cancellationToken))
        {
            return tenant.Status == status;
        }

        if (tenant.Status == status)
        {
            return true;
        }

        catalog.Entry(tenant).CurrentValues.SetValues(tenant with { Status = status });
        catalog.AdministrativeAudit.Add(AdministrativeAudit.TenantEvent(
            tenantId, eventId, actor, AuditAction.Update, clock.GetUtcNow()));
        await catalog.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<TenantLifecycleOperation?> ApproveAsync(Guid tenantId, Guid operationId, string targetRoute,
        DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken)
    {
        if (tenantId == Guid.Empty || operationId == Guid.Empty || startsAt >= endsAt)
        {
            return null;
        }

        await using var transaction = await catalog.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var tenant = await catalog.Tenants.SingleOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken);
        if (tenant is not { Status: TenantStatus.Active } || !CanMove(tenant.ConnectionReference, targetRoute))
        {
            return null;
        }

        var existing = await catalog.LifecycleOperations.FindAsync([operationId], cancellationToken);
        if (existing is not null)
        {
            return existing.TenantId == tenantId && existing.Kind == TenantOperationKind.Move &&
                existing.TargetRoute == targetRoute && existing.WindowStartsAt == startsAt &&
                existing.WindowEndsAt == endsAt ? existing : null;
        }

        if (startsAt <= clock.GetUtcNow() || await catalog.LifecycleOperations.AnyAsync(row => row.TenantId == tenantId &&
            row.Phase != TenantOperationPhase.Completed && row.Phase != TenantOperationPhase.Aborted, cancellationToken))
        {
            return null;
        }

        var operation = new TenantLifecycleOperation
        {
            OperationId = operationId,
            TenantId = tenantId,
            Kind = TenantOperationKind.Move,
            Phase = TenantOperationPhase.Approved,
            SourceRoute = tenant.ConnectionReference,
            TargetRoute = targetRoute,
            WindowStartsAt = startsAt,
            WindowEndsAt = endsAt,
            AdmissionGeneration = tenant.AdmissionGeneration,
        };
        catalog.LifecycleOperations.Add(operation);
        await catalog.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return operation;
    }

    public async Task<TenantLifecycleOperation?> CloseAndDrainAsync(Guid tenantId, Guid operationId,
        CancellationToken cancellationToken)
    {
        var planned = await catalog.LifecycleOperations.AsNoTracking().SingleOrDefaultAsync(row =>
            row.TenantId == tenantId && row.OperationId == operationId && row.Kind == TenantOperationKind.Move,
            cancellationToken);
        var beforeDrain = clock.GetUtcNow();
        if (planned is null || planned.Phase == TenantOperationPhase.Aborted ||
            planned.Phase == TenantOperationPhase.Approved &&
                (beforeDrain < planned.WindowStartsAt || beforeDrain >= planned.WindowEndsAt))
        {
            return null;
        }

        // An exclusive lease proves earlier admitted requests and jobs have exited.
        if (!await lease.AcquireAsync(tenantId, true, cancellationToken))
        {
            return null;
        }

        var operation = await catalog.LifecycleOperations.SingleOrDefaultAsync(row => row.TenantId == tenantId &&
            row.OperationId == operationId && row.Kind == TenantOperationKind.Move, cancellationToken);
        var tenant = await catalog.Tenants.SingleOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken);
        if (operation is null || tenant is null)
        {
            return null;
        }

        if (operation.Phase == TenantOperationPhase.Completed && tenant.Status == TenantStatus.Active &&
            tenant.ConnectionReference == operation.TargetRoute && tenant.AdmissionGeneration == operation.AdmissionGeneration)
        {
            return operation;
        }

        if (operation.Phase is TenantOperationPhase.Drained or TenantOperationPhase.Verified &&
            tenant.Status == TenantStatus.Maintenance &&
            tenant.AdmissionGeneration == operation.AdmissionGeneration && tenant.ConnectionReference == operation.SourceRoute)
        {
            return operation;
        }

        var now = clock.GetUtcNow();
        if (operation.Phase != TenantOperationPhase.Approved || tenant.Status != TenantStatus.Active ||
            tenant.ConnectionReference != operation.SourceRoute || tenant.AdmissionGeneration != operation.AdmissionGeneration ||
            now < operation.WindowStartsAt || now >= operation.WindowEndsAt)
        {
            return null;
        }

        operation.AdmissionGeneration = checked(tenant.AdmissionGeneration + 1);
        operation.Phase = TenantOperationPhase.Drained;
        catalog.Entry(tenant).CurrentValues.SetValues(tenant with
        {
            Status = TenantStatus.Maintenance,
            AdmissionGeneration = operation.AdmissionGeneration,
        });
        await catalog.SaveChangesAsync(cancellationToken);
        return operation;
    }

    public async Task<bool> CopyAndCutOverAsync(Guid tenantId, Guid operationId, AdministrativeActor actor,
        CancellationToken cancellationToken)
    {
        if (!await lease.AcquireAsync(tenantId, true, cancellationToken))
        {
            return false;
        }

        var operation = await catalog.LifecycleOperations.SingleOrDefaultAsync(row => row.TenantId == tenantId &&
            row.OperationId == operationId && row.Kind == TenantOperationKind.Move, cancellationToken);
        var tenant = await catalog.Tenants.SingleOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken);
        if (operation is null || tenant is null || operation.SourceRoute is null ||
            tenant.AdmissionGeneration != operation.AdmissionGeneration)
        {
            return false;
        }

        if (operation.Phase == TenantOperationPhase.Completed)
        {
            return tenant.Status == TenantStatus.Active && tenant.ConnectionReference == operation.TargetRoute;
        }

        if (tenant.Status != TenantStatus.Maintenance || tenant.ConnectionReference != operation.SourceRoute ||
            operation.Phase is not (TenantOperationPhase.Drained or TenantOperationPhase.Verified) ||
            clock.GetUtcNow() >= operation.WindowEndsAt || !CanMove(operation.SourceRoute, operation.TargetRoute))
        {
            return false;
        }

        await using var source = MoveDatabase(tenantId, operation.SourceRoute);
        await using var destination = MoveDatabase(tenantId, operation.TargetRoute);
        await using var sourceMaintenance = await PhysicalMaintenanceLease.TryAcquireAsync(source, cancellationToken);
        if (sourceMaintenance is null)
        {
            return false;
        }

        await using var destinationMaintenance = await PhysicalMaintenanceLease.TryAcquireAsync(destination, cancellationToken);
        if (destinationMaintenance is null)
        {
            return false;
        }

        var digest = await TenantMoveCopy.CopyAsync(source, destination, tenantId, operationId,
            operation.AdmissionGeneration, cancellationToken);
        if (operation.VerificationDigest is not null && operation.VerificationDigest != digest)
        {
            return false;
        }

        operation.VerificationDigest = digest;
        operation.Phase = TenantOperationPhase.Verified;
        await catalog.SaveChangesAsync(cancellationToken);
        if (clock.GetUtcNow() >= operation.WindowEndsAt)
        {
            return false;
        }

        var destinationFence = await destination.WriteFences.SingleAsync(cancellationToken);
        destinationFence.Closed = false;
        await destination.SaveChangesAsync(cancellationToken);
        if (clock.GetUtcNow() >= operation.WindowEndsAt)
        {
            destinationFence.Closed = true;
            await destination.SaveChangesAsync(cancellationToken);
            return false;
        }

        // The old store is fenced. The route and public admission are switched in one catalog commit.
        operation.Phase = TenantOperationPhase.Completed;
        operation.CutOverAt = clock.GetUtcNow();
        catalog.AdministrativeAudit.Add(AdministrativeAudit.TenantEvent(
            tenantId, AccountProofProtection.StableIdentity(operationId, "tenant-storage-cutover"),
            actor, AuditAction.Update, clock.GetUtcNow()));
        catalog.Entry(tenant).CurrentValues.SetValues(tenant with
        {
            Status = TenantStatus.Active,
            IsolationTier = IsolationTier.Dedicated,
            ConnectionReference = operation.TargetRoute,
        });
        await catalog.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> AbortBeforeCutOverAsync(Guid tenantId, Guid operationId, AdministrativeActor actor,
        CancellationToken cancellationToken)
    {
        if (!await lease.AcquireAsync(tenantId, true, cancellationToken))
        {
            return false;
        }

        var operation = await catalog.LifecycleOperations.SingleOrDefaultAsync(row => row.TenantId == tenantId &&
            row.OperationId == operationId && row.Kind == TenantOperationKind.Move, cancellationToken);
        var tenant = await catalog.Tenants.SingleOrDefaultAsync(row => row.TenantId == tenantId, cancellationToken);
        if (operation?.SourceRoute is not { } sourceRoute || tenant is null || tenant.ConnectionReference != sourceRoute ||
            tenant.AdmissionGeneration != operation.AdmissionGeneration)
        {
            return false;
        }

        if (operation.Phase == TenantOperationPhase.Aborted && tenant.Status == TenantStatus.Active)
        {
            return true;
        }

        if (operation.Phase is not (TenantOperationPhase.Approved or TenantOperationPhase.Drained or TenantOperationPhase.Verified))
        {
            return false;
        }

        if (tenant.Status == TenantStatus.Maintenance)
        {
            await using var destination = MoveDatabase(tenantId, operation.TargetRoute);
            await using var source = MoveDatabase(tenantId, sourceRoute);
            await using var sourceMaintenance = await PhysicalMaintenanceLease.TryAcquireAsync(source, cancellationToken);
            if (sourceMaintenance is null)
            {
                return false;
            }

            await using var destinationMaintenance = await PhysicalMaintenanceLease.TryAcquireAsync(destination, cancellationToken);
            if (destinationMaintenance is null)
            {
                return false;
            }

            var destinationFence = await destination.WriteFences.SingleOrDefaultAsync(cancellationToken);
            if (destinationFence is not null &&
                destinationFence.OperationId == operationId && destinationFence.Generation == operation.AdmissionGeneration)
            {
                destinationFence.Closed = true;
                await destination.SaveChangesAsync(cancellationToken);
            }

            var fence = await source.WriteFences.SingleOrDefaultAsync(cancellationToken);
            if (fence is null)
            {
                fence = new TenantWriteFence { TenantId = tenantId };
                source.WriteFences.Add(fence);
            }

            if (fence.Generation > operation.AdmissionGeneration)
            {
                return false;
            }

            fence.Generation = operation.AdmissionGeneration;
            fence.OperationId = operationId;
            fence.Closed = false;
            await source.SaveChangesAsync(cancellationToken);
        }
        else if (tenant.Status != TenantStatus.Active || operation.Phase != TenantOperationPhase.Approved)
        {
            return false;
        }

        operation.Phase = TenantOperationPhase.Aborted;
        catalog.AdministrativeAudit.Add(AdministrativeAudit.TenantEvent(
            tenantId, AccountProofProtection.StableIdentity(operationId, "tenant-storage-abort"),
            actor, AuditAction.Update, clock.GetUtcNow()));
        catalog.Entry(tenant).CurrentValues.SetValues(tenant with { Status = TenantStatus.Active });
        await catalog.SaveChangesAsync(cancellationToken);
        return true;
    }

    private TenantDbContext MoveDatabase(Guid tenantId, string route)
    {
        var connection = ReadMaintenanceConnection(route)
            ?? throw new InvalidOperationException("The configured move database is unavailable.");
        var binding = new TenantBinding();
        binding.Bind(tenantId, connection);
        return new TenantDbContext(new DbContextOptionsBuilder<TenantDbContext>().UseSqlServer(connection).Options, binding);
    }

    private bool CanMove(string sourceRoute, string targetRoute)
    {
        if (string.IsNullOrWhiteSpace(targetRoute) || targetRoute.Length > 128 ||
            ReadMaintenanceConnection(sourceRoute) is not { } source ||
            ReadMaintenanceConnection(targetRoute) is not { } target)
        {
            return false;
        }

        var sourceDatabase = new SqlConnectionStringBuilder(source);
        var targetDatabase = new SqlConnectionStringBuilder(target);
        return targetDatabase.InitialCatalog.Length > 0 &&
            (!string.Equals(sourceDatabase.DataSource, targetDatabase.DataSource, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(sourceDatabase.InitialCatalog, targetDatabase.InitialCatalog, StringComparison.OrdinalIgnoreCase));
    }

    private string? ReadMaintenanceConnection(string route)
    {
        if (configuration.GetConnectionString(route) is not { } regular ||
            configuration.GetConnectionString($"Maintenance:{route}") is not { } maintenance)
        {
            return null;
        }

        var expected = new SqlConnectionStringBuilder(regular);
        var actual = new SqlConnectionStringBuilder(maintenance);
        return string.Equals(expected.DataSource, actual.DataSource, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(expected.InitialCatalog, actual.InitialCatalog, StringComparison.OrdinalIgnoreCase)
            ? maintenance : null;
    }
}
