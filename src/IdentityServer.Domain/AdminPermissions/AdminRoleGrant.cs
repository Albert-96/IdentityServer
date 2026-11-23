namespace IdentityServer.Domain.AdminPermissions;

public sealed record AdminRoleGrant(
    Guid RoleGrantId, Guid PrincipalId, Guid TenantScope, string Role, string[] Permissions)
{
    public const string TenantAdmin = "tenant_admin";
    public const string RegisterClient = "client.register";
}
