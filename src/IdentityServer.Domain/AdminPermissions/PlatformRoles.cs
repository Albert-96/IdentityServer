namespace IdentityServer.Domain.AdminPermissions;

public static class PlatformRoles
{
    public static bool CanManageEmployees(IEnumerable<string> roles) =>
        roles.Contains(AdminRoleGrant.PlatformSuperAdmin, StringComparer.Ordinal);

    public static bool CanManageTenants(IEnumerable<string> roles) => roles.Any(role =>
        role is AdminRoleGrant.PlatformAdmin or AdminRoleGrant.PlatformSuperAdmin);

    public static bool IsTenantAdministrator(IEnumerable<AdminRoleGrant> grants, Guid tenantId, Guid principalId,
        string permission) => grants.Any(grant => grant.TenantScope == tenantId && grant.PrincipalId == principalId &&
        grant.Role == AdminRoleGrant.TenantAdmin && grant.Permissions.Contains(permission, StringComparer.Ordinal));
}
