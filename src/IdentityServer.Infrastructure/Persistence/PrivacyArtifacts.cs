using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed partial class PrivacyStore
{
    public async Task<PrivacyArtifact?> ReserveArtifactAsync(PrivacyLease lease, PrivacyArtifact artifact, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        CheckRoute(artifact.TenantId);
        if (lease.Owner.Account.TenantId != artifact.TenantId || lease.Owner.RequestId != artifact.RequestId ||
            !await Leased(lease, now).AnyAsync(cancellationToken))
        {
            return null;
        }

        var existing = await FindArtifactAsync(artifact, cancellationToken);
        if (existing is not null)
        {
            return existing.DeletionStatus == PrivacyArtifactDeletionStatus.PendingPublication ? existing : null;
        }

        database.PrivacyArtifacts.Add(artifact);
        return await TrySaveAsync(cancellationToken) ? artifact : await FindArtifactAsync(artifact, cancellationToken);
    }

    public async Task<bool> TryPublishAsync(PrivacyLease lease, PrivacyArtifact artifact, DateTimeOffset now, TimeSpan retention,
        PrivacyStoreProgress requiredProgress, CancellationToken cancellationToken)
    {
        CheckRoute(artifact.TenantId);
        if (retention <= TimeSpan.Zero || artifact.TenantId != lease.Owner.Account.TenantId ||
            artifact.RequestId != lease.Owner.RequestId)
        {
            return false;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var completed = await Leased(lease, now).Where(request => (request.StoreProgress & requiredProgress) == requiredProgress)
            .ExecuteUpdateAsync(set => set.SetProperty(request => request.Status, PrivacyRequestStatus.Complete)
                .SetProperty(request => request.CompletedAt, now)
                .SetProperty(request => request.LeaseUntil, (DateTimeOffset?)null), cancellationToken);
        var expiry = now + retention;
        if (completed != 1 || await Artifacts(artifact).Where(item => item.DeletionStatus == PrivacyArtifactDeletionStatus.PendingPublication &&
            item.ExpiresAt > now).ExecuteUpdateAsync(set => set.SetProperty(item => item.PublishedAt, now)
                .SetProperty(item => item.ExpiresAt, expiry)
                .SetProperty(item => item.DeletionStatus, PrivacyArtifactDeletionStatus.Published), cancellationToken) != 1)
        {
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<PrivacyArtifact?> ReadPublishedAsync(PrivacyOwner owner, PrivacyArtifactKind kind, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        (from request in Requests(owner)
         join artifact in database.PrivacyArtifacts.AsNoTracking()
             on new { request.TenantId, request.RequestId } equals new { artifact.TenantId, artifact.RequestId }
         where request.Status == PrivacyRequestStatus.Complete && artifact.Kind == kind &&
             artifact.DeletionStatus == PrivacyArtifactDeletionStatus.Published && artifact.ExpiresAt > now
         select artifact).SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<PrivacyArtifact>> ExpiredArtifactsAsync(Guid tenantId, DateTimeOffset now,
        CancellationToken cancellationToken) =>
        await database.PrivacyArtifacts.AsNoTracking().Where(artifact => artifact.TenantId == tenantId &&
            artifact.DeletionStatus != PrivacyArtifactDeletionStatus.Deleted && artifact.ExpiresAt <= now)
            .OrderBy(artifact => artifact.ExpiresAt).ThenBy(artifact => artifact.ArtifactId).Take(50).ToArrayAsync(cancellationToken);

    public async Task<bool> TryStartDeletionAsync(PrivacyArtifact artifact, DateTimeOffset now, CancellationToken cancellationToken)
    {
        CheckRoute(artifact.TenantId);
        var expired = Artifacts(artifact).Where(item => item.DeletionStatus != PrivacyArtifactDeletionStatus.Deleted &&
            item.ExpiresAt <= now);
        return await expired.ExecuteUpdateAsync(set =>
            set.SetProperty(item => item.DeletionStatus, PrivacyArtifactDeletionStatus.Deleting), cancellationToken) == 1;
    }

    public async Task<bool> TryFinishDeletionAsync(PrivacyArtifact artifact, CancellationToken cancellationToken)
    {
        CheckRoute(artifact.TenantId);
        var expired = Artifacts(artifact);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var deleted = await expired.Where(item => item.DeletionStatus == PrivacyArtifactDeletionStatus.Deleting)
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0 && await expired.AnyAsync(cancellationToken))
        {
            return false;
        }

        if (artifact is { Kind: PrivacyArtifactKind.ErasureReceipt, PublishedAt: not null })
        {
            // Keep independent replay evidence, while expiring the completed subject-linked receipt and job.
            await database.PrivacyRequests.Where(request => request.TenantId == artifact.TenantId &&
                request.RequestId == artifact.RequestId && request.Status == PrivacyRequestStatus.Complete &&
                !database.PrivacyArtifacts.Any(item => item.TenantId == request.TenantId && item.RequestId == request.RequestId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private IQueryable<PrivacyArtifact> Artifacts(PrivacyArtifact artifact) =>
        database.PrivacyArtifacts.Where(item => item.TenantId == artifact.TenantId && item.ArtifactId == artifact.ArtifactId &&
            item.RequestId == artifact.RequestId && item.Kind == artifact.Kind);

    private Task<PrivacyArtifact?> FindArtifactAsync(PrivacyArtifact artifact, CancellationToken cancellationToken) =>
        database.PrivacyArtifacts.AsNoTracking().SingleOrDefaultAsync(item => item.TenantId == artifact.TenantId &&
            item.RequestId == artifact.RequestId && item.Kind == artifact.Kind, cancellationToken);
}
