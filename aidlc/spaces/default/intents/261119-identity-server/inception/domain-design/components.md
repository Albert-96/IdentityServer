# Domain Components

```yaml
components:
  - name: Tenant
    summary: "Tenant discovery and storage routing"
    behaviour: "Own tenant lifecycle and storage-route changes. Resolve app hint, unique email domain or organization slug and supply the authoritative tenant context."
    responsibilities: ["Tenant discovery and storage routing"]
    depends_on: []
    dependents:
      - component: Identity
        interaction: "Use tenant discovery and storage routing"
      - component: ClientRegistry
        interaction: "Use tenant discovery and storage routing"
      - component: Authorization
        interaction: "Use tenant discovery and storage routing"
      - component: Audit
        interaction: "Use tenant discovery and storage routing"
      - component: Administration
        interaction: "Use tenant discovery and storage routing"
      - component: AccountExperience
        interaction: "Use tenant discovery and storage routing"
      - component: ServiceOperations
        interaction: "Use tenant discovery and storage routing"
    external_dependencies:
      - name: SQL Server
        kind: database
        purpose: Tenant catalog and database routing metadata
    entities:
      - name: TenantRecord
        identifier: TenantId
        attributes: [TenantId, Slug, DisplayName, Status, IsolationTier, Region, ConnectionReference]
      - name: TenantPolicy
        identifier: TenantId
        attributes: [TenantId, PasswordPolicy, MfaPolicy, TokenPolicy, RegistrationPolicy]
      - name: EmailDomainMapping
        identifier: MappingId
        attributes: [MappingId, TenantId, Domain]
  - name: Identity
    summary: "Accounts and authentication"
    behaviour: "Own accounts, membership, credential checks and a credentialless Platform Support user per tenant. Exclude support users from interactive sign-in, credential enrollment and reset, and federation linking. Publish permitted authentication and MFA outcomes to Audit."
    responsibilities: ["Accounts and authentication"]
    depends_on:
      - component: Audit
        interaction: "Submit sanitized authentication and MFA events"
        style: event
      - component: Tenant
        interaction: "Use tenant discovery and storage routing"
        style: sync
    dependents:
      - component: Authorization
        interaction: "Use accounts and authentication"
      - component: Administration
        interaction: "Use accounts and authentication"
      - component: AccountExperience
        interaction: "Use accounts and authentication"
    external_dependencies:
      - name: External OIDC providers
        kind: third-party-api
        purpose: Federated sign-in
    entities:
      - name: User
        identifier: UserId
        attributes: [UserId, TenantId, Email, UserName, Status, AccountKind]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Records the owning tenant
      - name: UserLogin
        identifier: LoginId
        attributes: [LoginId, TenantId, UserId, ProviderId, Subject]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Records the owning tenant
      - name: Invitation
        identifier: InvitationId
        attributes: [InvitationId, TenantId, Email, Status, Expiry]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Records the owning tenant
      - name: Authenticator
        identifier: AuthenticatorId
        attributes: [AuthenticatorId, TenantId, UserId, Method, Status]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Records the owning tenant
      - name: TenantIdentityProvider
        identifier: ProviderId
        attributes: [ProviderId, TenantId, Authority, ClientId, SecretReference, ClaimMapping]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Records the owning tenant
  - name: ClientRegistry
    summary: "Tenant applications, resources and scopes"
    behaviour: "Own tenant application registrations, scopes and client secret rotation. Validate sign-in and post-logout redirect URIs at registration and keep their exact values in separate attributes. Emit opaque registration and rotation audit events."
    responsibilities: ["Tenant applications, resources and scopes"]
    depends_on:
      - component: Audit
        interaction: "Submit registration and rotation events"
        style: event
      - component: Tenant
        interaction: "Use tenant discovery and storage routing"
        style: sync
    dependents:
      - component: Authorization
        interaction: "Use tenant applications, resources and scopes"
      - component: Administration
        interaction: "Use tenant applications, resources and scopes"
    external_dependencies:
      - name: Redis
        kind: cache
        purpose: Client and scope metadata
    entities:
      - name: Application
        identifier: ApplicationId
        attributes: [ApplicationId, TenantId, ClientId, RedirectUris, PostLogoutRedirectUris, Grants, Scopes, FirstParty, SecretMetadata]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Records the owning tenant
      - name: ApiScope
        identifier: ScopeId
        attributes: [ScopeId, TenantId, Name, Claims, ResourceId]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Records the owning tenant
      - name: ApiResource
        identifier: ResourceId
        attributes: [ResourceId, TenantId, Name, TokenPolicy]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Records the owning tenant
  - name: Authorization
    summary: "OAuth protocols, tokens, consents and sessions"
    behaviour: "Own OAuth issuance, grants, tokens and sessions. Match requested sign-in and post-logout redirect URIs against their respective registered values in ClientRegistry. Link each refresh-token family to its originating session and revoke only those families when it ends. Validate employee support exchange separately from general client exchange. Issue a ten-minute tenant- and audience-bound support access token with local support subject and opaque employee actor, without refresh. Record each support-token request centrally and emit audit outcomes."
    responsibilities: ["OAuth protocols, tokens, consents and sessions"]
    depends_on:
      - component: Audit
        interaction: "Submit issuance and revocation events"
        style: event
      - component: AdminPermissions
        interaction: "Check current employee role and permitted support scope"
        style: sync
      - component: Tenant
        interaction: "Use tenant discovery and storage routing"
        style: sync
      - component: Identity
        interaction: "Use accounts and authentication"
        style: sync
      - component: ClientRegistry
        interaction: "Use tenant applications, resources and scopes"
        style: sync
    dependents:
      - component: ApiValidation
        interaction: "Introspect opaque tokens only"
      - component: Administration
        interaction: "Use oauth protocols, tokens, consents and sessions"
      - component: AccountExperience
        interaction: "Use oauth protocols, tokens, consents and sessions"
      - component: ServiceOperations
        interaction: "Use oauth protocols, tokens, consents and sessions"
    external_dependencies:
      - name: Key vault
        kind: other
        purpose: Signing and encryption keys
    entities:
      - name: Grant
        identifier: GrantId
        attributes: [GrantId, TenantId, UserId, ApplicationId, Scopes, Status]
        references:
          - entity: User
            owned_by: Identity
            relationship: Identifies the consenting user when applicable
          - entity: Application
            owned_by: ClientRegistry
            relationship: Identifies the client
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Records the owning tenant
      - name: Token
        identifier: TokenId
        attributes: [TokenId, TenantId, GrantId, FamilyId, Status, Expiry]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Records the owning tenant
      - name: Session
        identifier: SessionId
        attributes: [SessionId, TenantId, UserId, Status, Expiry]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Records the owning tenant
      - name: RefreshTokenFamily
        identifier: FamilyId
        attributes: [FamilyId, TenantId, SessionId, GrantId, Status]
      - name: SupportTokenRequest
        identifier: RequestId
        attributes: [RequestId, ActorUserId, TargetTenantId, SupportUserId, RequestedAt, Outcome, TokenId, ExpiresAt]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Identifies the requested tenant
          - entity: User
            owned_by: Identity
            relationship: Identifies the employee and resolved support user by opaque identifiers
  - name: ApiValidation
    summary: "Shared API token validation"
    behaviour: "Verify signed JWT issuer, audience, expiration and expected tenant locally using cached issuer keys. Use Authorization only for opaque-token introspection, which checks live token status. Exchanged support access tokens use the existing access-token validation path with the internal tenant operations audience. Return a validated access-token principal to Administration."
    responsibilities: ["Shared API token validation"]
    depends_on:
      - component: Authorization
        interaction: "Introspect opaque tokens only"
        style: sync
    dependents:
      - component: Administration
        interaction: "Obtain a validated access-token principal for support operations"
    entities: []
  - name: Audit
    summary: "Official Tier 2 audit emission"
    behaviour: "Emit the official Tier 2 zero-PII audit stream through OpenTelemetry with opaque identifiers, timestamps and trace IDs. Authentication events include AuthMethod, Outcome and a SafeReasonCode from a controlled vocabulary. Omit the user identifier for unknown identities and exclude raw login input. Administrative CRUD events include the opaque actor, CrudAction, ObjectType, opaque ObjectId and Outcome. Include target tenant only for tenant-scoped actions. The observability platform stores, protects, searches and exports audit events. Surface interrupted delivery for recovery."
    responsibilities: ["Official Tier 2 audit emission"]
    depends_on:
      - component: Tenant
        interaction: "Use tenant discovery and storage routing"
        style: sync
    dependents:
      - component: Identity
        interaction: "Submit sanitized authentication and MFA events"
      - component: ClientRegistry
        interaction: "Submit registration and rotation events"
      - component: Authorization
        interaction: "Submit issuance and revocation events"
      - component: Administration
        interaction: "Submit sanitized administrative events"
      - component: ServiceOperations
        interaction: "Submit sanitized operational audit events"
    external_dependencies:
      - name: OpenTelemetry
        kind: other
        purpose: Export to the external observability platform
    entities:
      - name: AuditEvent
        identifier: EventId
        attributes: [EventId, Scope, TargetTenantId, ActorUserId, ObjectId, EventType, Outcome, Timestamp, TraceId, AuthMethod, SafeReasonCode, CrudAction, ObjectType]
        references:
          - entity: TenantRecord
            owned_by: Tenant
            relationship: Identifies the affected tenant when applicable
  - name: Administration
    summary: "Employee portal and tenant management entry points"
    behaviour: "Coordinate and resume employee-portal provisioning using Tenant and Identity, creating the first human tenant admin and one local support user without duplicates. Tenant admins manage users, client registrations, scopes, identity providers and consents through the portal and tenant-facing API, subject to operation permissions and target tenant and resource checks. A permitted registration operation can target any registration in the admin's tenant without a per-client assignment. Applicable API calls, including client registration management, require the tenant-admin scope. Use ApiValidation for exchanged support access tokens, then require the support scope, opaque employee actor, matching target tenant and permission for the requested support action. Write the validated local support subject as CreatedBy. Platform operators trigger migrations through the employee portal."
    responsibilities: ["Employee portal and tenant management entry points"]
    depends_on:
      - component: ApiValidation
        interaction: "Validate exchanged support access tokens through the shared access-token path"
        style: sync
      - component: ServiceOperations
        interaction: "Run storage migration for the authorized target"
        style: sync
      - component: AdminPermissions
        interaction: "Check employee and tenant operation grants"
        style: sync
      - component: Tenant
        interaction: "Use tenant discovery and storage routing"
        style: sync
      - component: Identity
        interaction: "Use accounts and authentication"
        style: sync
      - component: ClientRegistry
        interaction: "Use tenant applications, resources and scopes"
        style: sync
      - component: Authorization
        interaction: "Use oauth protocols, tokens, consents and sessions"
        style: sync
      - component: Audit
        interaction: "Submit sanitized administrative events"
        style: sync
    dependents: []
    entities: []
  - name: AccountExperience
    summary: "Sign-in and self-service interactions"
    behaviour: "Render neutral sign-in and tenant context, consent and account controls. Invoke component policies for invitation, sessions and grants. Keep public self-registration deferred for the initial release."
    responsibilities: ["Sign-in and self-service interactions"]
    depends_on:
      - component: Tenant
        interaction: "Use tenant discovery and storage routing"
        style: sync
      - component: Identity
        interaction: "Use accounts and authentication"
        style: sync
      - component: Authorization
        interaction: "Use oauth protocols, tokens, consents and sessions"
        style: sync
    dependents: []
    entities: []
  - name: ServiceOperations
    summary: "Housekeeping and operational readiness"
    behaviour: "Execute authorized storage migration, verify cutover and request route updates from Tenant. Prune expired tokens across active routes. Export restricted Tier 1 access and sanitized Tier 3 diagnostics via OpenTelemetry with trace context and publish Tier 4 traces and metrics. Deployment stays on hold."
    responsibilities: ["Housekeeping and operational readiness"]
    depends_on:
      - component: Tenant
        interaction: "Use tenant discovery and storage routing"
        style: sync
      - component: Authorization
        interaction: "Use oauth protocols, tokens, consents and sessions"
        style: sync
      - component: Audit
        interaction: "Submit sanitized operational audit events"
        style: sync
    dependents:
      - component: Administration
        interaction: "Run storage migration for the authorized target"
    external_dependencies:
      - name: OpenTelemetry
        kind: other
        purpose: Telemetry export
    entities: []
  - name: AdminPermissions
    summary: "Platform and tenant role grants"
    behaviour: "Enforce distinct grants over shared permission names. Only platform super admins manage platform admins. Bootstrap three named roots in the product tenant, with additional root provisioning restricted to maintenance outside the portal."
    responsibilities: ["Own role grants and permission evaluation"]
    depends_on: []
    dependents:
      - component: Authorization
        interaction: "Check current employee role and permitted support scope"
      - component: Administration
        interaction: "Check employee and tenant operation grants"
    entities:
      - name: AdminRoleGrant
        identifier: RoleGrantId
        attributes: [RoleGrantId, PrincipalId, Role, TenantScope, Permissions]
```

## Component Diagram

```mermaid
flowchart LR
  Tenant["Tenant"]
  Identity["Identity"]
  ClientRegistry["ClientRegistry"]
  Authorization["Authorization"]
  ApiValidation["ApiValidation"]
  Audit["Audit"]
  Administration["Administration"]
  AccountExperience["AccountExperience"]
  ServiceOperations["ServiceOperations"]
  AdminPermissions["AdminPermissions"]
  Identity --> Audit
  Identity --> Tenant
  ClientRegistry --> Audit
  ClientRegistry --> Tenant
  Authorization --> Audit
  Authorization --> AdminPermissions
  Authorization --> Tenant
  Authorization --> Identity
  Authorization --> ClientRegistry
  ApiValidation --> Authorization
  Audit --> Tenant
  Administration --> ServiceOperations
  Administration --> ApiValidation
  Administration --> AdminPermissions
  Administration --> Tenant
  Administration --> Identity
  Administration --> ClientRegistry
  Administration --> Authorization
  Administration -->|Submit sanitized administrative events| Audit
  AccountExperience --> Tenant
  AccountExperience --> Identity
  AccountExperience --> Authorization
  ServiceOperations --> Tenant
  ServiceOperations --> Authorization
  ServiceOperations -->|Submit sanitized operational audit events| Audit
```

<!-- Text fallback: The Depends On column lists every arrow from caller to dependency. -->

## Component Summary

| Component | Purpose | Depends On | Dependents | Entities Owned |
|---|---|---|---|---|
| Tenant | Tenant discovery and storage routing | None | Identity, ClientRegistry, Authorization, Audit, Administration, AccountExperience, ServiceOperations | TenantRecord, TenantPolicy, EmailDomainMapping |
| Identity | Accounts and authentication | Audit, Tenant | Authorization, Administration, AccountExperience | User, UserLogin, Invitation, Authenticator, TenantIdentityProvider |
| ClientRegistry | Tenant applications, resources and scopes | Audit, Tenant | Authorization, Administration | Application, ApiScope, ApiResource |
| Authorization | OAuth protocols, tokens, consents and sessions | Audit, AdminPermissions, Tenant, Identity, ClientRegistry | ApiValidation, Administration, AccountExperience, ServiceOperations | Grant, Token, Session, RefreshTokenFamily, SupportTokenRequest |
| ApiValidation | Shared API token validation | Authorization | Administration | None |
| Audit | Official Tier 2 audit emission | Tenant | Identity, ClientRegistry, Authorization, Administration, ServiceOperations | AuditEvent |
| Administration | Employee portal and tenant management entry points | ApiValidation, ServiceOperations, AdminPermissions, Tenant, Identity, ClientRegistry, Authorization, Audit | None | None |
| AccountExperience | Sign-in and self-service interactions | Tenant, Identity, Authorization | None | None |
| ServiceOperations | Housekeeping and operational readiness | Tenant, Authorization, Audit | Administration | None |
| AdminPermissions | Platform and tenant role grants | None | Authorization, Administration | AdminRoleGrant |

## Entity Ownership

| Entity | Owning Component | Identifier | Attributes | References |
|---|---|---|---|---|
| TenantRecord | Tenant | TenantId | TenantId, Slug, DisplayName, Status, IsolationTier, Region, ConnectionReference | None declared |
| TenantPolicy | Tenant | TenantId | TenantId, PasswordPolicy, MfaPolicy, TokenPolicy, RegistrationPolicy | None declared |
| EmailDomainMapping | Tenant | MappingId | MappingId, TenantId, Domain | None declared |
| User | Identity | UserId | UserId, TenantId, Email, UserName, Status, AccountKind | TenantRecord |
| UserLogin | Identity | LoginId | LoginId, TenantId, UserId, ProviderId, Subject | TenantRecord |
| Invitation | Identity | InvitationId | InvitationId, TenantId, Email, Status, Expiry | TenantRecord |
| Authenticator | Identity | AuthenticatorId | AuthenticatorId, TenantId, UserId, Method, Status | TenantRecord |
| TenantIdentityProvider | Identity | ProviderId | ProviderId, TenantId, Authority, ClientId, SecretReference, ClaimMapping | TenantRecord |
| Application | ClientRegistry | ApplicationId | ApplicationId, TenantId, ClientId, RedirectUris, PostLogoutRedirectUris, Grants, Scopes, FirstParty, SecretMetadata | TenantRecord |
| ApiScope | ClientRegistry | ScopeId | ScopeId, TenantId, Name, Claims, ResourceId | TenantRecord |
| ApiResource | ClientRegistry | ResourceId | ResourceId, TenantId, Name, TokenPolicy | TenantRecord |
| Grant | Authorization | GrantId | GrantId, TenantId, UserId, ApplicationId, Scopes, Status | User, Application, TenantRecord |
| Token | Authorization | TokenId | TokenId, TenantId, GrantId, FamilyId, Status, Expiry | TenantRecord |
| Session | Authorization | SessionId | SessionId, TenantId, UserId, Status, Expiry | TenantRecord |
| RefreshTokenFamily | Authorization | FamilyId | FamilyId, TenantId, SessionId, GrantId, Status | None declared |
| SupportTokenRequest | Authorization | RequestId | RequestId, ActorUserId, TargetTenantId, SupportUserId, RequestedAt, Outcome, TokenId, ExpiresAt | TenantRecord, User |
| AuditEvent | Audit | EventId | EventId, Scope, TargetTenantId, ActorUserId, ObjectId, EventType, Outcome, Timestamp, TraceId, AuthMethod, SafeReasonCode, CrudAction, ObjectType | TenantRecord |
| AdminRoleGrant | AdminPermissions | RoleGrantId | RoleGrantId, PrincipalId, Role, TenantScope, Permissions | None declared |

## External Dependencies

| Component | Dependency | Kind | Purpose |
|---|---|---|---|
| Tenant | SQL Server | database | Tenant catalog and database routing metadata |
| Identity | External OIDC providers | third-party-api | Federated sign-in |
| ClientRegistry | Redis | cache | Client and scope metadata |
| Authorization | Key vault | other | Signing and encryption keys |
| Audit | OpenTelemetry | other | Export to the external observability platform |
| ServiceOperations | OpenTelemetry | other | Telemetry export |

## Rationale

Tenant owns catalog and routing. Administration coordinates provisioning and ServiceOperations executes migration. Separating AdminPermissions lets support issuance check employee grants without depending on the portal. Identity, ClientRegistry, Authorization, Administration and ServiceOperations supply audit events. Audit emits each Tier 2 record once. The observability platform is the only surface for authorized viewing, search, and export across Tier 1 access logs, Tier 2 audit logs, and Tier 3 diagnostic logs.

## Sources


- [Requirements](../requirements-analysis/requirements.md)
- [User stories](../user-stories/stories.md)
- [Team practices](../practices-discovery/team-practices.md)
- [Design decisions](domain-design-questions.md)
