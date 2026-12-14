using System.Data;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class InitialPlatformAdministrators(TenantDbContext database, TenantBinding binding)
{
    public async Task<bool> BindAsync(Guid productTenant, IReadOnlyCollection<Guid> members,
        CancellationToken cancellationToken)
    {
        var requested = members.Distinct().ToArray();
        if (binding.TenantId != productTenant || requested.Length != 3 || members.Count != 3 ||
            requested.Contains(Guid.Empty))
        {
            return false;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var existing = await database.AdminRoleGrants.Where(grant => grant.TenantScope == productTenant &&
            grant.Role == AdminRoleGrant.PlatformSuperAdmin).ToArrayAsync(cancellationToken);
        if (existing.Length != 0)
        {
            var initial = existing.Where(grant => grant.RoleGrantId == InitialGrantId(productTenant, grant.PrincipalId))
                .Select(grant => grant.PrincipalId).ToHashSet();
            return initial.SetEquals(requested);
        }

        var eligible = await VerifiedEmployees(productTenant).Where(user => requested.Contains(user.UserId))
            .CountAsync(cancellationToken);
        if (eligible != 3)
        {
            return false;
        }

        database.AdminRoleGrants.AddRange(requested.Select(member => new AdminRoleGrant(
            InitialGrantId(productTenant, member), member, productTenant, AdminRoleGrant.PlatformSuperAdmin, [])));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static Guid InitialGrantId(Guid productTenant, Guid member) =>
        AccountProofProtection.StableIdentity(productTenant, $"initial-platform-root:{member:N}");

    public async Task<bool> GrantAdditionalAsync(Guid productTenant, Guid member, CancellationToken cancellationToken)
    {
        if (binding.TenantId != productTenant || member == Guid.Empty)
        {
            return false;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var rootGrants = database.AdminRoleGrants.Where(grant => grant.TenantScope == productTenant &&
            grant.Role == AdminRoleGrant.PlatformSuperAdmin);
        if (!await VerifiedEmployees(productTenant).AnyAsync(user => user.UserId == member, cancellationToken) ||
            await rootGrants.CountAsync(cancellationToken) < 3)
        {
            return false;
        }

        if (!await rootGrants.AnyAsync(grant => grant.PrincipalId == member, cancellationToken))
        {
            database.AdminRoleGrants.Add(new(Guid.NewGuid(), member, productTenant, AdminRoleGrant.PlatformSuperAdmin, []));
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return true;
    }

    private IQueryable<TenantUser> VerifiedEmployees(Guid productTenant) =>
        database.Users.Where(user => user.TenantId == productTenant &&
            user.Status == UserStatus.Active && user.AccountKind == AccountKind.Human &&
            (database.Invitations.Any(invite => invite.TenantId == productTenant && invite.RedeemedUserId == user.UserId &&
                invite.Status == InvitationStatus.Redeemed) ||
             database.UserLogins.Any(login => login.TenantId == productTenant && login.UserId == user.UserId)));
}
