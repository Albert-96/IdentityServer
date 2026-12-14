namespace IdentityServer.Domain.Identity;

public enum InvitationStatus { Pending, Redeemed, Cancelled, Expired }
public enum IdentityProviderStatus { Disabled, Enabled }

public sealed record Invitation(Guid TenantId, Guid InvitationId, string InviteeEmail,
    Guid PendingUserId, DateTimeOffset ExpiresAt, string ProofVerifier)
{
    public Guid? RedeemedUserId { get; set; }
    public Guid? CreatedByUserId { get; init; }
    public InvitationStatus Status { get; set; }
}

public sealed record TenantIdentityProvider(Guid TenantId, Guid ProviderId, string Authority,
    string ClientId, string? SecretReference, string ClaimMapping, IdentityProviderStatus Status, long Revision)
{
    public string? DisplayName { get; init; }
}

public sealed record UserLogin(Guid TenantId, Guid LoginId, Guid UserId, Guid ProviderId,
    string ValidatedIssuer, string ExternalSubject);
