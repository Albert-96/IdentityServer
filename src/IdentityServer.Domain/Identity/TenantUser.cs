namespace IdentityServer.Domain.Identity;

public enum UserStatus { Active, Disabled, Invited, RecoveryRequired }
public enum AccountKind { Human, PlatformSupport }

public sealed record TenantUser(
    Guid TenantId, Guid UserId, string Email, string UserName,
    UserStatus Status, AccountKind AccountKind, string? CredentialReference)
{
    public string? DisplayName { get; set; }
    public long CredentialVersion { get; set; }
    public DateTimeOffset? LockoutUntil { get; set; }
    public int FailedCredentialAttempts { get; set; }
}
