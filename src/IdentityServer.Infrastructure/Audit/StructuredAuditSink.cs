using IdentityServer.Application.Audit;
using IdentityServer.Domain.Audit;
using Microsoft.Extensions.Logging;

namespace IdentityServer.Infrastructure.Audit;

public sealed partial class StructuredAuditSink(ILoggerFactory loggerFactory) : IAuditSink
{
    private readonly ILogger logger = loggerFactory.CreateLogger("IdentityServer.Audit.Tier2");

    public ValueTask<AuditSubmission> SubmitAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            WriteEvent(logger, auditEvent.EventId, auditEvent.Scope, auditEvent.EventType, auditEvent.Outcome,
                auditEvent.Timestamp, auditEvent.TraceId, auditEvent.TargetTenantId, auditEvent.ActorUserId,
                auditEvent.ObjectId, auditEvent.AuthMethod, auditEvent.SafeReasonCode, auditEvent.CrudAction, auditEvent.ObjectType);
            return ValueTask.FromResult(AuditSubmission.Accepted);
        }
        catch (AggregateException)
        {
            // Microsoft.Extensions.Logging wraps provider submission failures in AggregateException.
            return ValueTask.FromResult(AuditSubmission.RetryableFailure);
        }
    }

    [LoggerMessage(EventId = 2000, Level = LogLevel.Information,
        Message = "Audit {EventId} {Scope} {EventType} {Outcome} {Timestamp} {TraceId} {TargetTenantId} {ActorUserId} {ObjectId} {AuthMethod} {SafeReasonCode} {CrudAction} {ObjectType}")]
    private static partial void WriteEvent(
        ILogger logger, Guid eventId, AuditScope scope, AuditEventType eventType, AuditOutcome outcome, DateTimeOffset timestamp,
        string traceId, Guid? targetTenantId, Guid? actorUserId, Guid? objectId, AuthenticationMethod? authMethod,
        AuditReason? safeReasonCode, AuditAction? crudAction, AuditObjectType? objectType);
}
