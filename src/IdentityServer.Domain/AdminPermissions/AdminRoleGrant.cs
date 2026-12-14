namespace IdentityServer.Domain.AdminPermissions;

public sealed record AdminRoleGrant(
    Guid RoleGrantId, Guid PrincipalId, Guid TenantScope, string Role, string[] Permissions)
{
    public const string TenantAdmin = "tenant_admin";
    public const string ReadOnlySupport = "tenant_read_only_support";
    public const string PlatformSuperAdmin = "platform_super_admin";
    public const string PlatformAdmin = "platform_admin";
    public const string RegisterClient = "client.register";
    public const string ManageAccounts = "account.manage";
    public const string ManageProviders = "provider.manage";
    public const string ManageConsents = "consent.manage";
    public const string DelegateTenantRoles = "tenant-admin.delegate";
    public const string ManageClientCredentials = "client.credentials.manage";
}
