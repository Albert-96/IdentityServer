namespace IdentityServer.Domain.Authorization;

public enum SessionStatus { Active, Expired, Revoked }

public sealed record SharedSession(Guid SessionId, Guid TenantId, Guid UserId, SessionStatus Status, DateTimeOffset Expiry)
{
    public bool IsUsable(Guid tenantId, Guid userId, DateTimeOffset now) =>
        Status == SessionStatus.Active && TenantId == tenantId && UserId == userId && Expiry > now;
}
