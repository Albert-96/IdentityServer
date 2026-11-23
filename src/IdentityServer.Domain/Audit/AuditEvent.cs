namespace IdentityServer.Domain.Audit;

public enum AuditScope { Tenant, Platform }
public enum AuditEventType { Authentication, ClientRegistration }
public enum AuditOutcome { Succeeded, Denied, Failed }
public enum AuthenticationMethod { Password }
public enum AuditReason { InvalidCredentials, DependencyUnavailable, Throttled }
public enum AuditAction { Create }
public enum AuditObjectType { Client }

public sealed record AuditEvent(
    Guid EventId, AuditScope Scope, AuditEventType EventType, AuditOutcome Outcome, DateTimeOffset Timestamp,
    string TraceId, Guid? TargetTenantId, Guid? ActorUserId, Guid? ObjectId,
    AuthenticationMethod? AuthMethod, AuditReason? SafeReasonCode,
    AuditAction? CrudAction, AuditObjectType? ObjectType);
