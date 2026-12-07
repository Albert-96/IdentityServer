using IdentityServer.Domain.Identity;

namespace IdentityServer.Application.Identity;

public interface IAccountProofStore
{
    Task<bool> TryCreateProofsAsync(TenantAccountId account, long credentialVersion,
        IReadOnlyList<AccountProof> proofs, CancellationToken cancellationToken);
    Task<AccountProof?> ReadProofAsync(TenantAccountId account, Guid operationId, AccountProofPurpose purpose,
        DateTimeOffset now, CancellationToken cancellationToken);
    Task<IReadOnlyList<AccountProof>> ReadEmailProofsAsync(TenantAccountId account, Guid operationId,
        DateTimeOffset now, CancellationToken cancellationToken);
    Task<RecoveryOperation?> TryOpenRecoveryAsync(AccountProof proof, RecoveryOperation operation,
        DateTimeOffset now, CancellationToken cancellationToken);
    Task<RecoveryOperation?> ReadRecoveryAsync(Guid tenantId, Guid operationId, DateTimeOffset now,
        CancellationToken cancellationToken);
    Task<IReadOnlyList<RecoveryOperation>> ReadPendingRevocationsAsync(Guid tenantId, DateTimeOffset now,
        CancellationToken cancellationToken);
    Task<bool> TryCommitPasswordResetAsync(RecoveryOperation operation, string currentEmail, string passwordVerifier,
        DateTimeOffset now, CancellationToken cancellationToken);
    Task<bool> TryCompleteRevocationAsync(RecoveryOperation operation, DateTimeOffset now, TimeSpan lease,
        CancellationToken cancellationToken);
    Task<bool> TryConfirmEmailAsync(AccountProof proof, string expectedEmail, string newEmail, string normalizedEmail,
        DateTimeOffset now, CancellationToken cancellationToken);
}
