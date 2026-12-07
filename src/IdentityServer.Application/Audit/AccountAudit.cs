using IdentityServer.Application.Identity;
using IdentityServer.Domain.Audit;

namespace IdentityServer.Application.Audit;

public sealed record AccountAuditContext(Guid TenantId, Guid? ActorId, Guid OperationId, string TraceId);

public sealed class AccountAudit(AuditSubmissionService audit, TimeProvider clock)
{
    public ValueTask<AuditSubmission> AuthenticationAsync(AccountAuditContext context, AuthenticationMethod method,
        AuditOutcome outcome, AuditReason? reason, CancellationToken cancellationToken) =>
        audit.SubmitAsync(new(AccountProofProtection.StableIdentity(context.OperationId, $"{context.TenantId:N}:authentication:{method}"),
            AuditScope.Tenant, AuditEventType.Authentication, outcome, clock.GetUtcNow(), context.TraceId, context.TenantId,
            context.ActorId, null, method, reason, null, null), cancellationToken);

    public ValueTask<AuditSubmission> MutationAsync(AccountAuditContext context, AuditEventType eventType,
        AuditAction action, AuditObjectType objectType, Guid? objectId, AuditOutcome outcome, CancellationToken cancellationToken) =>
        audit.SubmitAsync(new(MutationIdentity(context, eventType, action, objectType),
            AuditScope.Tenant, eventType, outcome, clock.GetUtcNow(), context.TraceId, context.TenantId,
            context.ActorId, objectId, null, null, action, objectType), cancellationToken);

    public static Guid MutationIdentity(AccountAuditContext context, AuditEventType eventType, AuditAction action, AuditObjectType objectType) =>
        AccountProofProtection.StableIdentity(context.OperationId, $"{context.TenantId:N}:{eventType}:{action}:{objectType}");
}
