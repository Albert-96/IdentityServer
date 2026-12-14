using System.Text.Json;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;

namespace IdentityServer.Infrastructure.Persistence;

public sealed record AdministrativeActor(Guid EmployeeId, string TraceId);

internal static class AdministrativeAudit
{
    internal static AdministrativeAuditHandoff TenantEvent(Guid tenantId, Guid operationId, AdministrativeActor actor,
        AuditAction action, DateTimeOffset now)
    {
        var entry = new AuditEvent(operationId, AuditScope.Tenant, AuditEventType.PlatformAdministration,
            AuditOutcome.Succeeded, now, actor.TraceId, tenantId, actor.EmployeeId, tenantId, null, null,
            action, AuditObjectType.Tenant);

        return new AdministrativeAuditHandoff
        {
            EventId = entry.EventId,
            TenantId = tenantId,
            SafePayload = JsonSerializer.Serialize(entry),
            CreatedAt = now,
        };
    }
}
