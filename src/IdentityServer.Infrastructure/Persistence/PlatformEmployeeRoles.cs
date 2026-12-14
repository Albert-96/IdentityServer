using System.Data;
using System.Text.Json;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class PlatformEmployeeRoles(TenantDbContext database, TimeProvider clock)
{
    public async Task<bool> SetAdministratorAsync(Guid productTenant, AdministrativeActor actor, Guid member,
        Guid operationId, bool enabled, CancellationToken cancellationToken)
    {
        if (member == Guid.Empty || operationId == Guid.Empty)
        {
            return false;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var actorGrants = await database.AdminRoleGrants.Where(row => row.TenantScope == productTenant &&
            row.PrincipalId == actor.EmployeeId).Select(row => row.Role).ToListAsync(cancellationToken);
        if (!PlatformRoles.CanManageEmployees(actorGrants) || !await database.Users.AnyAsync(row =>
            row.TenantId == productTenant && row.UserId == actor.EmployeeId && row.AccountKind == AccountKind.Human &&
            row.Status == UserStatus.Active, cancellationToken) || !await database.Users.AnyAsync(row =>
            row.TenantId == productTenant && row.UserId == member && row.AccountKind == AccountKind.Human &&
            row.Status == UserStatus.Active, cancellationToken))
        {
            return false;
        }

        var auditId = AccountProofProtection.StableIdentity(operationId, "employee-platform-administrator");
        var prior = await database.AdministrativeAudit.SingleOrDefaultAsync(row => row.TenantId == productTenant &&
            row.EventId == auditId, cancellationToken);
        if (prior is not null)
        {
            var eventData = JsonSerializer.Deserialize<AuditEvent>(prior.SafePayload);
            return eventData?.ObjectId == member && eventData.ActorUserId == actor.EmployeeId &&
                eventData.CrudAction == (enabled ? AuditAction.Create : AuditAction.Delete);
        }

        var existing = await database.AdminRoleGrants.SingleOrDefaultAsync(row => row.TenantScope == productTenant &&
            row.PrincipalId == member && row.Role == AdminRoleGrant.PlatformAdmin, cancellationToken);
        if (enabled && existing is null)
        {
            database.AdminRoleGrants.Add(new AdminRoleGrant(Guid.NewGuid(), member, productTenant, AdminRoleGrant.PlatformAdmin, []));
        }
        else if (!enabled && existing is not null)
        {
            database.AdminRoleGrants.Remove(existing);
        }

        var now = clock.GetUtcNow();
        var audit = new AuditEvent(auditId, AuditScope.Platform, AuditEventType.PlatformAdministration,
            AuditOutcome.Succeeded, now, actor.TraceId, null, actor.EmployeeId, member, null, null,
            enabled ? AuditAction.Create : AuditAction.Delete, AuditObjectType.EmployeeRole);
        database.AdministrativeAudit.Add(new()
        {
            EventId = auditId,
            TenantId = productTenant,
            CreatedAt = now,
            SafePayload = JsonSerializer.Serialize(audit),
        });
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
