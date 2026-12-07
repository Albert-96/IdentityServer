namespace IdentityServer.Domain.Authorization;

public enum SessionStatus { Active, Expired, Revoked }
public enum AuthenticationAssurance { Unknown, Primary, MultiFactor }

public sealed record SharedSession(Guid SessionId, Guid TenantId, Guid UserId, SessionStatus Status, DateTimeOffset Expiry)
{
    public DateTimeOffset? AuthenticatedAt { get; init; }
    public AuthenticationAssurance Assurance { get; init; }
    public DateTimeOffset? IdleExpiresAt { get; init; }
    public DateTimeOffset? AbsoluteExpiresAt { get; init; }
    public long CredentialVersion { get; init; }

    public bool IsUsable(Guid tenantId, Guid userId, DateTimeOffset now) =>
        SessionId != Guid.Empty && TenantId != Guid.Empty && UserId != Guid.Empty &&
        CredentialVersion >= 0 && Status == SessionStatus.Active && TenantId == tenantId && UserId == userId &&
        Expiry > now && (IdleExpiresAt ?? Expiry) > now && (AbsoluteExpiresAt ?? Expiry) > now;
}
