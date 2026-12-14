using System.Data;
using System.Text.Json;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class TenantAdministratorRoles(TenantDbContext database, TenantBinding binding, TimeProvider clock)
{
    private static readonly string[] DelegablePermissions =
    [
        AdminRoleGrant.RegisterClient, AdminRoleGrant.ManageClientCredentials, AdminRoleGrant.ManageAccounts,
        AdminRoleGrant.ManageProviders, AdminRoleGrant.ManageConsents, AdminRoleGrant.DelegateTenantRoles,
    ];

    public async Task<bool> AssignAsync(Guid tenant, Guid member, Guid operationId, AdministrativeActor actor,
        bool platformAdministrator, string[] permissions, CancellationToken cancellationToken)
    {
        if (binding.TenantId != tenant || member == Guid.Empty || operationId == Guid.Empty ||
            permissions is not { Length: > 0 } || permissions.Distinct(StringComparer.Ordinal).Count() != permissions.Length ||
            permissions.Any(permission => !DelegablePermissions.Contains(permission, StringComparer.Ordinal)))
        {
            return false;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (!await database.Users.AnyAsync(user => user.TenantId == tenant && user.UserId == member &&
                user.AccountKind == AccountKind.Human && user.Status == UserStatus.Active, cancellationToken))
        {
            return false;
        }

        if (!platformAdministrator)
        {
            var actorGrant = await database.AdminRoleGrants.FirstOrDefaultAsync(grant => grant.TenantScope == tenant &&
                grant.PrincipalId == actor.EmployeeId && grant.Role == AdminRoleGrant.TenantAdmin, cancellationToken);
            if (actorGrant is null || !actorGrant.Permissions.Contains(AdminRoleGrant.DelegateTenantRoles, StringComparer.Ordinal) ||
                permissions.Any(permission => !actorGrant.Permissions.Contains(permission, StringComparer.Ordinal)))
            {
                return false;
            }
        }

        var eventId = AccountProofProtection.StableIdentity(operationId, "tenant-admin-assignment");
        var existing = await database.AdminRoleGrants.SingleOrDefaultAsync(grant => grant.TenantScope == tenant &&
            grant.PrincipalId == member && grant.Role == AdminRoleGrant.TenantAdmin, cancellationToken);
        var prior = await database.AdministrativeAudit.AsNoTracking().SingleOrDefaultAsync(row => row.TenantId == tenant &&
            row.EventId == eventId, cancellationToken);
        if (prior is not null)
        {
            var audit = JsonSerializer.Deserialize<AuditEvent>(prior.SafePayload);
            return audit?.ActorUserId == actor.EmployeeId && audit.ObjectId == member && existing is not null &&
                existing.Permissions.ToHashSet(StringComparer.Ordinal).SetEquals(permissions);
        }

        if (existing is null)
        {
            database.AdminRoleGrants.Add(new(Guid.NewGuid(), member, tenant, AdminRoleGrant.TenantAdmin, permissions));
        }
        else
        {
            database.Entry(existing).Property(grant => grant.Permissions).CurrentValue = permissions;
        }

        var now = clock.GetUtcNow();
        var record = new AuditEvent(eventId, AuditScope.Tenant, AuditEventType.PlatformAdministration,
            AuditOutcome.Succeeded, now, actor.TraceId, tenant, actor.EmployeeId, member, null, null,
            existing is null ? AuditAction.Create : AuditAction.Update, AuditObjectType.EmployeeRole);
        database.AdministrativeAudit.Add(new() { TenantId = tenant, EventId = eventId, CreatedAt = now,
            SafePayload = JsonSerializer.Serialize(record) });
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
