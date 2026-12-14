using System.Data;
using IdentityServer.Domain.Tenants;
using Microsoft.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class AuthorizationPruner(TenantDbContext database, TenantOperationLease admission)
{
    public async Task<PruneResult> PruneAsync(TenantRecord tenant, DateTimeOffset cutoff, int batchSize,
        CancellationToken cancellationToken)
    {
        if (tenant.Status != TenantStatus.Active || batchSize is < 1 or > 500 ||
            !await admission.IsHeldAsync(tenant.TenantId, cancellationToken))
        {
            return new(false, 0, 0);
        }

        await using var maintenance = await PhysicalMaintenanceLease.TryAcquireAsync(database, cancellationToken);
        if (maintenance is null)
        {
            return new(false, 0, 0);
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var fence = await database.WriteFences.AsNoTracking().SingleOrDefaultAsync(
            row => row.TenantId == tenant.TenantId, cancellationToken);
        if (fence is null ? tenant.AdmissionGeneration != 0 :
            fence.Closed || fence.Generation != tenant.AdmissionGeneration)
        {
            return new(false, 0, 0);
        }

        var time = cutoff.UtcDateTime;
        var tokenIds = await database.Tokens.Where(row => row.TenantId == tenant.TenantId &&
                row.ExpirationDate != null && row.ExpirationDate <= time)
            .OrderBy(row => row.ExpirationDate).ThenBy(row => row.Id)
            .Select(row => row.Id).Take(batchSize).ToListAsync(cancellationToken);
        var tokens = await database.Tokens.Where(row => row.TenantId == tenant.TenantId &&
            tokenIds.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);

        var grantIds = await database.Grants.Where(row => row.TenantId == tenant.TenantId &&
                row.CreationDate < time && (row.Status == Statuses.Revoked || row.Type == AuthorizationTypes.AdHoc) &&
                !database.Tokens.Any(token => token.TenantId == tenant.TenantId &&
                    EF.Property<Guid?>(token, "AuthorizationId") == row.Id))
            .OrderBy(row => row.CreationDate).ThenBy(row => row.Id)
            .Select(row => row.Id).Take(batchSize).ToListAsync(cancellationToken);
        var grants = await database.Grants.Where(row => row.TenantId == tenant.TenantId &&
            grantIds.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);

        if (!await admission.IsHeldAsync(tenant.TenantId, cancellationToken))
        {
            return new(false, 0, 0);
        }

        await transaction.CommitAsync(cancellationToken);
        return new(true, tokens, grants);
    }
}

public sealed record PruneResult(bool Completed, int Tokens, int Authorizations);
