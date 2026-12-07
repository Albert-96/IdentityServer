namespace IdentityServer.Domain.Identity;

public enum AuthenticatorMethod { Totp, RecoveryCode, Passkey }
public enum AuthenticatorStatus { Pending, Enrolled, Consumed, Revoked }
public enum AccountProofPurpose { ResetPassword, ConfirmOldEmail, ConfirmNewEmail, ConfirmFactorEnrollment }
public enum AccountProofStatus { Pending, Consumed, Expired, Superseded }
public enum RecoveryOperationStatus { Verified, RevocationPending, Complete }

public sealed record Authenticator(Guid TenantId, Guid AuthenticatorId, Guid UserId,
    AuthenticatorMethod Method, string ProtectedMaterial)
{
    public AuthenticatorStatus Status { get; set; }
    public long? LastAcceptedStep { get; set; }
    public byte[]? CredentialId { get; init; }
    public byte[]? PublicKey { get; init; }
}

public sealed record AccountProof(Guid TenantId, Guid UserId, Guid OperationId, AccountProofPurpose Purpose,
    string DestinationBinding, string ProofVerifier, DateTimeOffset ExpiresAt)
{
    public AccountProofStatus Status { get; set; }
}

public sealed record RecoveryOperation(Guid TenantId, Guid OperationId, Guid UserId, string StatusVerifier,
    DateTimeOffset ExpiresAt)
{
    public long CredentialVersionCutoff { get; set; }
    public RecoveryOperationStatus Status { get; set; }
    public DateTimeOffset? LeaseUntil { get; set; }
}
