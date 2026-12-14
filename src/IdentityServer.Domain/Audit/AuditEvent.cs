namespace IdentityServer.Domain.Audit;

public enum AuditScope { Tenant, Platform }
public enum AuditEventType { Authentication, ClientRegistration, FactorChanged, TokenRevocation, AccountAdministration, ClientCredentialChanged, PlatformAdministration }
public enum AuditOutcome { Succeeded, Denied, Failed }
public enum AuthenticationMethod { Password, Federation, Totp, Passkey, RecoveryCode }
public enum AuditReason { InvalidCredentials, DependencyUnavailable, Throttled, Expired, PolicyDenied }
public enum AuditAction { Create, Update, Delete, Revoke }
public enum AuditObjectType { Client, Authenticator, AuthorizationGrant, Session, Invitation, Account, IdentityProvider, PrivacyRequest, Token, Tenant, EmployeeRole, SupportRequest, Scope, ApiResource }

public sealed record AuditEvent(
    Guid EventId, AuditScope Scope, AuditEventType EventType, AuditOutcome Outcome, DateTimeOffset Timestamp,
    string TraceId, Guid? TargetTenantId, Guid? ActorUserId, Guid? ObjectId,
    AuthenticationMethod? AuthMethod, AuditReason? SafeReasonCode,
    AuditAction? CrudAction, AuditObjectType? ObjectType);
