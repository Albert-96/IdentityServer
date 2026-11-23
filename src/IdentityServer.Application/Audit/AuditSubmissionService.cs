using IdentityServer.Domain.Audit;

namespace IdentityServer.Application.Audit;

public sealed class AuditSubmissionService(IAuditSink sink)
{
    public ValueTask<AuditSubmission> SubmitAsync(AuditEvent entry, CancellationToken cancellationToken)
    {
        if (!IsValid(entry))
        {
            return ValueTask.FromResult(AuditSubmission.InvalidEvent);
        }

        return sink.SubmitAsync(entry, cancellationToken);
    }

    private static bool IsValid(AuditEvent entry)
    {
        if (entry.EventId == Guid.Empty || entry.Timestamp == default ||
            entry.TraceId is not { Length: 32 } || !entry.TraceId.All(char.IsAsciiHexDigit) ||
            entry.TraceId.All(character => character == '0') || !Enum.IsDefined(entry.Outcome) ||
            entry.ActorUserId == Guid.Empty || entry.ObjectId == Guid.Empty)
        {
            return false;
        }

        var scopeIsValid = entry.Scope switch
        {
            AuditScope.Platform => entry.TargetTenantId is null,
            AuditScope.Tenant => entry.TargetTenantId is { } target && target != Guid.Empty,
            _ => false,
        };
        if (!scopeIsValid)
        {
            return false;
        }

        return entry.EventType switch
        {
            AuditEventType.Authentication => entry.AuthMethod == AuthenticationMethod.Password
                && entry.CrudAction is null && entry.ObjectType is null && entry.ObjectId is null
                && (entry.Outcome == AuditOutcome.Succeeded
                    ? entry.SafeReasonCode is null && entry.ActorUserId.HasValue && entry.TargetTenantId.HasValue
                    : entry.SafeReasonCode is { } reason && Enum.IsDefined(reason)),
            AuditEventType.ClientRegistration => entry.AuthMethod is null && entry.SafeReasonCode is null
                && entry.CrudAction == AuditAction.Create && entry.ObjectType == AuditObjectType.Client
                && entry.TargetTenantId.HasValue && entry.ActorUserId.HasValue &&
                (entry.Outcome != AuditOutcome.Succeeded || entry.ObjectId.HasValue),
            _ => false,
        };
    }
}
