namespace IdentityServer.Domain.Identity;

public enum UserStatus { Active, Disabled }
public enum AccountKind { Human }

public sealed record TenantUser(
    Guid TenantId, Guid UserId, string Email, string UserName,
    UserStatus Status, AccountKind AccountKind, string CredentialReference);
