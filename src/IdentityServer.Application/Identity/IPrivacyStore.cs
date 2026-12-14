namespace IdentityServer.Application.Identity;

using IdentityServer.Domain.Identity;

public sealed record PrivacyOwner(TenantAccountId Account, Guid RequestId);
public sealed record AccountExport(Guid SubjectId, string Email, AuthenticatorMethod[] EnrolledMethods, string? DisplayName = null);
public sealed record PrivacyLease(PrivacyOwner Owner, DateTimeOffset Deadline);
public sealed record InterruptedErasure(PrivacyOwner Owner, string PolicyRevision, DateTimeOffset AuthorizationCutoff);
public sealed record ErasureRecoveryJournal(IReadOnlyList<ErasureReplayEntry> Completed, IReadOnlyList<InterruptedErasure> Pending);

public interface IPrivacyStore
{
    Task<PrivacyRequest?> ReadRequestAsync(PrivacyOwner owner, CancellationToken cancellationToken);
    Task<bool> TryCreateVerifiedAsync(PrivacyRequest request, CancellationToken cancellationToken);
    Task<PrivacyLease?> TryClaimAsync(PrivacyOwner owner, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken);
    Task<bool> TryProgressAsync(PrivacyLease lease, PrivacyStoreProgress progress, DateTimeOffset now,
        CancellationToken cancellationToken);
    Task<bool> TryReleaseAsync(PrivacyLease lease, DateTimeOffset now, CancellationToken cancellationToken);
    Task<IReadOnlyList<PrivacyOwner>> ReadPendingAsync(Guid tenantId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<AccountExport?> ReadExportAsync(TenantAccountId account, CancellationToken cancellationToken);
    Task<bool> TryEraseIdentityAsync(PrivacyLease lease, DateTimeOffset now, CancellationToken cancellationToken);
    Task<PrivacyArtifact?> ReserveArtifactAsync(PrivacyLease lease, PrivacyArtifact artifact, DateTimeOffset now,
        CancellationToken cancellationToken);
    Task<bool> TryPublishAsync(PrivacyLease lease, PrivacyArtifact artifact, DateTimeOffset now, TimeSpan retention,
        PrivacyStoreProgress requiredProgress, CancellationToken cancellationToken);
    Task<PrivacyArtifact?> ReadPublishedAsync(PrivacyOwner owner, PrivacyArtifactKind kind, DateTimeOffset now,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<PrivacyArtifact>> ExpiredArtifactsAsync(Guid tenantId, DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> TryStartDeletionAsync(PrivacyArtifact artifact, DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> TryFinishDeletionAsync(PrivacyArtifact artifact, CancellationToken cancellationToken);
}

public interface IPrivateAccountStorage
{
    Task StoreOnceAsync(PrivacyArtifact artifact, ReadOnlyMemory<byte> contents, CancellationToken cancellationToken);
    Task<byte[]?> ReadAsync(PrivacyArtifact artifact, CancellationToken cancellationToken);
    Task DeleteAsync(PrivacyArtifact artifact, CancellationToken cancellationToken);
}

public interface IErasureReplayStore
{
    Task VerifyReadyAsync(PrivacyOwner owner, string policyRevision, DateTimeOffset authorizationCutoff,
        CancellationToken cancellationToken);
    Task ReserveAsync(PrivacyOwner owner, string policyRevision, DateTimeOffset authorizationCutoff,
        CancellationToken cancellationToken);
    Task RequireReservationAsync(PrivacyOwner owner, string policyRevision, DateTimeOffset authorizationCutoff,
        CancellationToken cancellationToken);
    Task<ErasureReplayEntry> CommitAsync(PrivacyOwner owner, string policyRevision, DateTimeOffset authorizationCutoff,
        DateTimeOffset now,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<ErasureReplayEntry>> ReadAsync(Guid tenantId, long after, long through,
        CancellationToken cancellationToken);
    Task<ErasureRecoveryJournal> ReadRecoveryJournalAsync(Guid tenantId, CancellationToken cancellationToken);
    Guid ReadSubject(ErasureReplayEntry entry);
}
