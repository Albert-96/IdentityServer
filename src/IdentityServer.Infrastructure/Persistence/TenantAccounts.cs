using IdentityServer.Application.Identity;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class TenantAccounts(TenantDbContext database) : ITenantAccounts
{
    public Task<TenantUser?> FindByNameAsync(Guid tenantId, string normalizedName, CancellationToken cancellationToken) =>
        database.Users.AsNoTracking().SingleOrDefaultAsync(user =>
            user.TenantId == tenantId && user.UserName == normalizedName, cancellationToken);

    public Task<TenantUser?> FindByIdAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        database.Users.AsNoTracking().SingleOrDefaultAsync(user =>
            user.TenantId == tenantId && user.UserId == userId, cancellationToken);

    public Task<TenantUser?> FindByEmailAsync(Guid tenantId, string normalizedEmail, CancellationToken cancellationToken) =>
        database.Users.AsNoTracking().SingleOrDefaultAsync(user =>
            user.TenantId == tenantId && EF.Property<string>(user, "NormalizedEmail") == normalizedEmail, cancellationToken);

    public Task<bool> HasRegistrationPermissionAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        (from grant in database.AdminRoleGrants.AsNoTracking()
         join user in database.Users.AsNoTracking()
             on new { TenantId = grant.TenantScope, UserId = grant.PrincipalId } equals new { user.TenantId, user.UserId }
         where grant.TenantScope == tenantId && user.UserId == userId && user.Status == UserStatus.Active
             && grant.Role == AdminRoleGrant.TenantAdmin && grant.Permissions.Contains(AdminRoleGrant.RegisterClient)
         select grant.RoleGrantId).AnyAsync(cancellationToken);

    public Task<bool> HasAccountAdministrationPermissionAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        (from grant in database.AdminRoleGrants.AsNoTracking()
         join user in database.Users.AsNoTracking()
             on new { TenantId = grant.TenantScope, UserId = grant.PrincipalId } equals new { user.TenantId, user.UserId }
         where grant.TenantScope == tenantId && user.UserId == userId && user.Status == UserStatus.Active &&
             user.AccountKind == AccountKind.Human && grant.Role == AdminRoleGrant.TenantAdmin
         select grant.RoleGrantId).AnyAsync(cancellationToken);

    public Task<bool> HasClientCredentialPermissionAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        (from grant in database.AdminRoleGrants.AsNoTracking()
         join user in database.Users.AsNoTracking()
             on new { TenantId = grant.TenantScope, UserId = grant.PrincipalId } equals new { user.TenantId, user.UserId }
         where grant.TenantScope == tenantId && user.UserId == userId && user.Status == UserStatus.Active &&
             user.AccountKind == AccountKind.Human && grant.Role == AdminRoleGrant.TenantAdmin &&
             grant.Permissions.Contains(AdminRoleGrant.ManageClientCredentials)
         select grant.RoleGrantId).AnyAsync(cancellationToken);
}
