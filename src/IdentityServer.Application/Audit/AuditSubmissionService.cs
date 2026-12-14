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
            AuditEventType.Authentication => entry.AuthMethod is { } method && Enum.IsDefined(method)
                && entry.CrudAction is null && entry.ObjectType is null && entry.ObjectId is null
                && (entry.Outcome == AuditOutcome.Succeeded
                    ? entry.SafeReasonCode is null && entry.ActorUserId.HasValue && entry.TargetTenantId.HasValue
                    : entry.SafeReasonCode is { } reason && Enum.IsDefined(reason)),
            AuditEventType.ClientRegistration => entry.AuthMethod is null && entry.SafeReasonCode is null
                && entry.CrudAction == AuditAction.Create && entry.ObjectType == AuditObjectType.Client
                && entry.TargetTenantId.HasValue && entry.ActorUserId.HasValue &&
                (entry.Outcome != AuditOutcome.Succeeded || entry.ObjectId.HasValue),
            AuditEventType.ClientCredentialChanged => IsAccountMutation(entry, AuditObjectType.Client) &&
                entry.CrudAction == AuditAction.Update,
            AuditEventType.FactorChanged => IsAccountMutation(entry, AuditObjectType.Authenticator) &&
                entry.CrudAction is AuditAction.Create or AuditAction.Update or AuditAction.Delete,
            AuditEventType.TokenRevocation => entry.CrudAction == AuditAction.Revoke &&
                (IsAccountMutation(entry, AuditObjectType.AuthorizationGrant, AuditObjectType.Session) ||
                 entry.Scope == AuditScope.Tenant && entry.ObjectType == AuditObjectType.Token && entry.ObjectId.HasValue &&
                 entry.ActorUserId is null && entry.AuthMethod is null && entry.SafeReasonCode is null &&
                 entry.Outcome == AuditOutcome.Succeeded),
            AuditEventType.AccountAdministration => IsAccountMutation(entry, AuditObjectType.Invitation, AuditObjectType.Account,
                AuditObjectType.IdentityProvider, AuditObjectType.PrivacyRequest) &&
                entry.CrudAction is AuditAction.Create or AuditAction.Update or AuditAction.Delete,
            AuditEventType.PlatformAdministration => entry.ActorUserId.HasValue && entry.ObjectId.HasValue &&
                entry.AuthMethod is null && entry.SafeReasonCode is null &&
                entry.CrudAction is AuditAction.Create or AuditAction.Update or AuditAction.Delete &&
                entry.ObjectType is AuditObjectType.Tenant or AuditObjectType.EmployeeRole or AuditObjectType.SupportRequest or
                    AuditObjectType.Client or AuditObjectType.Scope or AuditObjectType.ApiResource,
            _ => false,
        };
    }

    private static bool IsAccountMutation(AuditEvent entry, params AuditObjectType[] allowedObjects) =>
        entry.Scope == AuditScope.Tenant && entry.ActorUserId.HasValue && entry.AuthMethod is null &&
        entry.ObjectType is { } type && allowedObjects.Contains(type) &&
        (entry.Outcome != AuditOutcome.Succeeded || entry.ObjectId.HasValue && entry.SafeReasonCode is null) &&
        (entry.SafeReasonCode is null || Enum.IsDefined(entry.SafeReasonCode.Value));
}
