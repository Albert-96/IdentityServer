namespace IdentityServer.Domain.Identity;

public enum PrivacyOperation { Export, Erase }
public enum PrivacyRequestStatus { Received, Verified, Processing, RetryRequired, Complete, Declined }
public enum PrivacyArtifactKind { Export, ErasureReceipt }
public enum PrivacyArtifactDeletionStatus { PendingPublication, Published, Deleting, Deleted }

[Flags]
public enum PrivacyStoreProgress { None = 0, Identity = 1, Authorization = 2, RecoveryEvidence = 4 }

public sealed record PrivacyRequest(Guid TenantId, Guid RequestId, Guid SubjectId, PrivacyOperation Operation)
{
    public PrivacyRequestStatus Status { get; set; }
    public string? PolicyRevision { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public PrivacyStoreProgress StoreProgress { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
}

public sealed record PrivacyArtifact(Guid TenantId, Guid ArtifactId, Guid RequestId, PrivacyArtifactKind Kind,
    string PrivateStorageReference, DateTimeOffset ExpiresAt)
{
    public DateTimeOffset? PublishedAt { get; set; }
    public PrivacyArtifactDeletionStatus DeletionStatus { get; set; }
}

public sealed record ErasureReplayEntry(Guid RequestId, Guid TenantId, string ProtectedSubjectReference,
    string PolicyRevision, long CompletionSequence, DateTimeOffset CommittedAt, DateTimeOffset? AuthorizationCutoff = null);

public sealed record RecoveryCheckpoint(Guid TenantId, string BackupCheckpoint,
    long ErasureWatermark, long CredentialWatermark);
