using IdentityServer.Application.Audit;
using IdentityServer.Domain.Audit;
using Microsoft.Extensions.Logging;

namespace IdentityServer.Infrastructure.Audit;

public sealed class StructuredAuditSink(ILoggerFactory loggerFactory) : IAuditSink
{
    private const string MessageTemplate = "Audit {EventId} {Scope} {EventType} {Outcome} {Timestamp} {TraceId} {TargetTenantId} {ActorUserId} {ObjectId} {AuthMethod} {SafeReasonCode} {CrudAction} {ObjectType}";
    private readonly ILogger logger = loggerFactory.CreateLogger("IdentityServer.Audit.Tier2");

    public ValueTask<AuditSubmission> SubmitAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            WriteEvent(auditEvent);
            return ValueTask.FromResult(AuditSubmission.Accepted);
        }
        catch (AggregateException)
        {
            // Microsoft.Extensions.Logging wraps provider submission failures in AggregateException.
            return ValueTask.FromResult(AuditSubmission.RetryableFailure);
        }
    }

    private void WriteEvent(AuditEvent auditEvent)
    {
        if (!logger.IsEnabled(LogLevel.Information))
        {
            return;
        }

        KeyValuePair<string, object?>[] fields =
        [
            new(nameof(AuditEvent.EventId), auditEvent.EventId),
            new(nameof(AuditEvent.Scope), auditEvent.Scope),
            new(nameof(AuditEvent.EventType), auditEvent.EventType),
            new(nameof(AuditEvent.Outcome), auditEvent.Outcome),
            new(nameof(AuditEvent.Timestamp), auditEvent.Timestamp),
            new(nameof(AuditEvent.TraceId), auditEvent.TraceId),
            new(nameof(AuditEvent.TargetTenantId), auditEvent.TargetTenantId),
            new(nameof(AuditEvent.ActorUserId), auditEvent.ActorUserId),
            new(nameof(AuditEvent.ObjectId), auditEvent.ObjectId),
            new(nameof(AuditEvent.AuthMethod), auditEvent.AuthMethod),
            new(nameof(AuditEvent.SafeReasonCode), auditEvent.SafeReasonCode),
            new(nameof(AuditEvent.CrudAction), auditEvent.CrudAction),
            new(nameof(AuditEvent.ObjectType), auditEvent.ObjectType),
            new("{OriginalFormat}", MessageTemplate),
        ];

        logger.Log(LogLevel.Information, new EventId(2000, nameof(WriteEvent)), fields, null,
            static (state, _) => "Audit " + string.Join(" ", state.SkipLast(1).Select(field =>
                field.Value is null ? "(null)" : Convert.ToString(field.Value, System.Globalization.CultureInfo.InvariantCulture))));
    }
}
