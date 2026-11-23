namespace IdentityServer.Domain.Authorization;

public enum BrowserRequestStatus { Pending, CodeIssued, Redeemed, Denied, Expired }

public sealed record BrowserAuthorizationRequest(
    Guid RequestId, string ClientId, string RedirectUri, string CodeChallenge,
    string[] Scopes, string? State, string? Nonce, DateTimeOffset Expiry,
    Guid? TenantId = null, Guid? ApplicationId = null,
    Guid? UserId = null, Guid? SessionId = null,
    BrowserRequestStatus Status = BrowserRequestStatus.Pending)
{
    public bool IsPending(DateTimeOffset now) => Status == BrowserRequestStatus.Pending && Expiry > now;
}
