namespace IdentityServer.Domain.Authorization;

public enum BrowserRequestStatus { Pending, CodeIssued, Redeemed, Denied, Expired }

public sealed record BrowserAuthorizationRequest(
    Guid RequestId, string ClientId, string RedirectUri, string CodeChallenge,
    string[] Scopes, string? State, string? Nonce, DateTimeOffset Expiry,
    Guid? TenantId = null, Guid? ApplicationId = null,
    Guid? UserId = null, Guid? SessionId = null,
    BrowserRequestStatus Status = BrowserRequestStatus.Pending)
{
    public long? PrimaryCredentialVersion { get; init; }
    public DateTimeOffset? PrimaryAuthenticatedAt { get; init; }
    public TimeSpan? MaximumAge { get; init; }
    public AuthenticationAssurance RequestedAssurance { get; init; }
    public bool Passive { get; init; }
    public bool RequireLogin { get; init; }
    public bool RequireConsent { get; init; }
    public string? DPoPKeyThumbprint { get; init; }
    public DeviceBrowserVerification? DeviceVerification { get; init; }

    public bool IsPending(DateTimeOffset now) => Status == BrowserRequestStatus.Pending && Expiry > now;
}

public sealed record DeviceBrowserVerification(Guid TransactionId, string TenantHint, string UserCode);
