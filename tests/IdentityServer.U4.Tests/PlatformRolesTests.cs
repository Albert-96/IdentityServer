using IdentityServer.Domain.AdminPermissions;

namespace IdentityServer.U4.Tests;

public sealed class PlatformRolesTests
{
    [Theory]
    [InlineData(AdminRoleGrant.PlatformSuperAdmin, true, true)]
    [InlineData(AdminRoleGrant.PlatformAdmin, false, true)]
    [InlineData(AdminRoleGrant.TenantAdmin, false, false)]
    [InlineData("platform_super_admin ", false, false)]
    public void EmployeeRolesGrantOnlyTheIntendedCapabilities(string role, bool employees, bool tenants)
    {
        Assert.Equal(employees, PlatformRoles.CanManageEmployees([role]));
        Assert.Equal(tenants, PlatformRoles.CanManageTenants([role]));
    }

    [Fact]
    public void ARegistrationGrantIsBoundToItsTenantPrincipalAndOperation()
    {
        var tenant = Guid.NewGuid();
        var principal = Guid.NewGuid();
        AdminRoleGrant[] grants = [
            new(Guid.NewGuid(), principal, tenant, AdminRoleGrant.TenantAdmin, [AdminRoleGrant.RegisterClient]),
        ];

        Assert.True(PlatformRoles.IsTenantAdministrator(grants, tenant, principal, AdminRoleGrant.RegisterClient));
        Assert.False(PlatformRoles.IsTenantAdministrator(grants, Guid.NewGuid(), principal, AdminRoleGrant.RegisterClient));
        Assert.False(PlatformRoles.IsTenantAdministrator(grants, tenant, Guid.NewGuid(), AdminRoleGrant.RegisterClient));
        Assert.False(PlatformRoles.IsTenantAdministrator(grants, tenant, principal, AdminRoleGrant.ManageClientCredentials));
    }
}
