namespace IdentityServer.Application.Authorization;

public sealed record VerifiedSubjectRequest(Guid RequestId, Guid TenantId, Guid SubjectId);

public sealed record AuthorizationRecord(Guid Id, string Kind, string? Status, DateTime? Expiry);

public sealed record AuthorizationRecordPage(
    IReadOnlyList<AuthorizationRecord> Records, Guid? NextCursor);

public sealed record AuthorizationErasureResult(Guid RequestId, int GrantsRemoved, int TokensRemoved, bool RetainedRecords);

public interface IAuthorizationSubjectData
{
    Task<AuthorizationRecordPage> ExportAsync(VerifiedSubjectRequest request, Guid? cursor, CancellationToken cancellationToken);
    Task RevokeAsync(VerifiedSubjectRequest request, CancellationToken cancellationToken);
    Task<AuthorizationErasureResult> EraseAsync(VerifiedSubjectRequest request, DateTime retentionCutoffUtc, CancellationToken cancellationToken);
}
