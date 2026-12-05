# Browser Sign-in Entities

The first slice uses tenant-qualified identities and registrations. It adds short-lived authorization context for the browser flow. Configured values and references are logical shapes.

```yaml
entities:
  - name: TenantRecord
    owner: Tenant
    description: "Configured tenant and trusted storage route"
    attributes:
      - {"name":"TenantId","type":"opaque identifier","required":true,"unique":true}
      - {"name":"Slug","type":"organization code","required":true,"unique":true,"constraints":"Canonical compare"}
      - {"name":"DisplayName","type":"text","required":true}
      - {"name":"Status","type":"enum","required":true,"allowed":["active","suspended"]}
      - {"name":"IsolationTier","type":"enum","required":true,"allowed":["pooled","dedicated"]}
      - {"name":"Region","type":"deployment region","required":false}
      - {"name":"ConnectionReference","type":"protected storage reference","required":true}
    constraints:
      - "Only active tenants can start or resume the flow."
      - "The resolved tenant owns every downstream data route."
  - name: EmailDomainMapping
    owner: Tenant
    description: "Domain candidate used by tenant discovery"
    attributes:
      - {"name":"MappingId","type":"opaque identifier","required":true,"unique":true}
      - {"name":"TenantId","type":"opaque identifier","required":true,"references":"TenantRecord.TenantId"}
      - {"name":"Domain","type":"normalized email domain","required":true}
    constraints:
      - "TenantId and Domain are unique as a pair."
      - "A domain can map to multiple tenants."
  - name: User
    owner: Identity
    description: "A seeded tenant member and protected local credential reference"
    attributes:
      - {"name":"TenantId","type":"opaque identifier","required":true,"references":"TenantRecord.TenantId"}
      - {"name":"UserId","type":"opaque identifier","required":true}
      - {"name":"Email","type":"email","required":true}
      - {"name":"UserName","type":"normalized text","required":true}
      - {"name":"Status","type":"enum","required":true,"allowed":["active","disabled"]}
      - {"name":"AccountKind","type":"enum","required":true,"allowed":["human"]}
      - {"name":"CredentialReference","type":"protected non-reversible credential reference","required":true}
    constraints:
      - "TenantId and UserId form the identity key. TenantId and UserName qualify local credential lookup."
  - name: AdminRoleGrant
    owner: AdminPermissions
    description: "Operation permission held by the test tenant admin"
    attributes:
      - {"name":"RoleGrantId","type":"opaque identifier","required":true,"unique":true}
      - {"name":"PrincipalId","type":"opaque identifier","required":true,"references":"User.UserId within TenantScope"}
      - {"name":"TenantScope","type":"opaque identifier","required":true,"references":"TenantRecord.TenantId"}
      - {"name":"Role","type":"enum","required":true,"allowed":["tenant_admin"]}
      - {"name":"Permissions","type":"set of operation permissions","required":true}
    constraints:
      - "A grant applies only to its TenantScope."
  - name: Application
    owner: ClientRegistry
    description: "Tenant-specific registration for the confidential test web client"
    attributes:
      - {"name":"ApplicationId","type":"opaque identifier","required":true,"unique":true}
      - {"name":"TenantId","type":"opaque identifier","required":true,"references":"TenantRecord.TenantId"}
      - {"name":"ClientId","type":"opaque client identifier","required":true}
      - {"name":"ClientType","type":"enum","required":true,"allowed":["confidential"]}
      - {"name":"RedirectUris","type":"set of registered absolute URIs","required":true,"minItems":1}
      - {"name":"PostLogoutRedirectUris","type":"set of registered absolute URIs","required":true,"default":[]}
      - {"name":"Grants","type":"set of grant identifiers","required":true,"allowed":["authorization_code"]}
      - {"name":"Scopes","type":"set of allowed scope identifiers","required":true}
      - {"name":"FirstParty","type":"boolean","required":true}
      - {"name":"SecretMetadata","type":"protected verifier and non-secret issuance metadata","required":true}
    constraints:
      - "TenantId and ClientId are unique together."
      - "All allowed API scopes resolve in the same tenant."
      - "Authenticate the client using its protected verifier."
  - name: ApiScope
    owner: ClientRegistry
    description: "Permitted scope selecting the sample API and allowed claims"
    attributes:
      - {"name":"ScopeId","type":"opaque identifier","required":true,"unique":true}
      - {"name":"TenantId","type":"opaque identifier","required":true,"references":"TenantRecord.TenantId"}
      - {"name":"Name","type":"scope name","required":true}
      - {"name":"Claims","type":"set of approved claim names","required":true}
      - {"name":"ResourceId","type":"opaque identifier","required":true,"references":"ApiResource.ResourceId"}
    constraints:
      - "Scope and resource have the same tenant."
  - name: ApiResource
    owner: ClientRegistry
    description: "The sample API audience and token policy"
    attributes:
      - {"name":"ResourceId","type":"opaque identifier","required":true,"unique":true}
      - {"name":"TenantId","type":"opaque identifier","required":true,"references":"TenantRecord.TenantId"}
      - {"name":"Name","type":"resource audience identifier","required":true}
      - {"name":"TokenPolicy","type":"signed access token policy","required":true}
    constraints:
      - "The configured sample API expects one audience and trusted tenant."
  - name: AuthorizationRequest
    owner: Authorization
    description: "Short-lived browser flow context and single-use code binding"
    attributes:
      - {"name":"RequestId","type":"opaque identifier","required":true,"unique":true}
      - {"name":"TenantId","type":"opaque identifier","required":false,"references":"TenantRecord.TenantId once resolved"}
      - {"name":"ApplicationId","type":"opaque identifier","required":false,"references":"Application.ApplicationId once bound"}
      - {"name":"ClientId","type":"opaque client identifier","required":true}
      - {"name":"RedirectUri","type":"exact registered URI","required":true}
      - {"name":"CodeChallenge","type":"S256 challenge","required":true}
      - {"name":"Scopes","type":"requested scope set","required":true}
      - {"name":"State","type":"opaque client correlation","required":false}
      - {"name":"Nonce","type":"opaque client correlation","required":false}
      - {"name":"CodeDigest","type":"protected single-use code verifier","required":false}
      - {"name":"Status","type":"enum","required":true,"allowed":["pending","code_issued","redeemed","denied","expired"]}
      - {"name":"Expiry","type":"UTC instant","required":true}
    constraints:
      - "ApplicationId and TenantId are bound together before any client redirect."
      - "The code digest is usable only while issued and unexpired."
  - name: Grant
    owner: Authorization
    description: "Tenant-bound authorization and the approved scope set"
    attributes:
      - {"name":"GrantId","type":"opaque identifier","required":true,"unique":true}
      - {"name":"TenantId","type":"opaque identifier","required":true,"references":"TenantRecord.TenantId"}
      - {"name":"UserId","type":"opaque identifier","required":true,"references":"User.UserId within TenantId"}
      - {"name":"ApplicationId","type":"opaque identifier","required":true,"references":"Application.ApplicationId"}
      - {"name":"Scopes","type":"approved scope set","required":true}
      - {"name":"Status","type":"enum","required":true,"allowed":["active","revoked"]}
    constraints:
      - "Subject, client and requested resource scopes must be in the same tenant."
  - name: Session
    owner: Authorization
    description: "Browser SSO session bound to user and tenant"
    attributes:
      - {"name":"SessionId","type":"opaque identifier","required":true,"unique":true}
      - {"name":"TenantId","type":"opaque identifier","required":true,"references":"TenantRecord.TenantId"}
      - {"name":"UserId","type":"opaque identifier","required":true,"references":"User.UserId within TenantId"}
      - {"name":"Status","type":"enum","required":true,"allowed":["active","expired","revoked"]}
      - {"name":"Expiry","type":"UTC instant","required":true}
    constraints:
      - "All replicas check the same expiry, tenant and subject."
  - name: Token
    owner: Authorization
    description: "Persisted issuance record for a user-bound token"
    attributes:
      - {"name":"TokenId","type":"opaque identifier","required":true,"unique":true}
      - {"name":"TenantId","type":"opaque identifier","required":true,"references":"TenantRecord.TenantId"}
      - {"name":"GrantId","type":"opaque identifier","required":true,"references":"Grant.GrantId"}
      - {"name":"Status","type":"enum","required":true,"allowed":["active","revoked"]}
      - {"name":"Expiry","type":"UTC instant","required":true}
    constraints:
      - "Resolve the subject from its same-tenant grant and retain only permitted storage fields."
      - "Privacy projections exclude raw credentials and tokens."
  - name: AuditEvent
    owner: Audit
    description: "Allow-listed event from a U1 sign-in or admin registration"
    attributes:
      - {"name":"EventId","type":"opaque identifier","required":true,"unique":true}
      - {"name":"Scope","type":"enum","required":true,"allowed":["tenant","platform"]}
      - {"name":"TargetTenantId","type":"opaque identifier","required":false}
      - {"name":"ActorUserId","type":"opaque identifier","required":false}
      - {"name":"ObjectId","type":"opaque identifier","required":false}
      - {"name":"EventType","type":"enum","required":true,"allowed":["authentication","client_registration"]}
      - {"name":"Outcome","type":"enum","required":true,"allowed":["succeeded","denied","failed"]}
      - {"name":"Timestamp","type":"UTC instant","required":true}
      - {"name":"TraceId","type":"trace identifier","required":true}
      - {"name":"AuthMethod","type":"approved method","required":false}
      - {"name":"SafeReasonCode","type":"approved reason code","required":false}
      - {"name":"CrudAction","type":"approved action","required":false}
      - {"name":"ObjectType","type":"approved object class","required":false}
    constraints:
      - "Tenant scope carries an opaque target tenant. Unknown subjects omit the actor. Sign-in and administrative events use the fields required by their event type."
relationships:
  - {"from":"TenantRecord","to":"EmailDomainMapping","cardinality":"1 to 0..many"}
  - {"from":"TenantRecord","to":"User","cardinality":"1 to 0..many"}
  - {"from":"TenantRecord","to":"Application","cardinality":"1 to 0..many"}
  - {"from":"TenantRecord","to":"ApiResource","cardinality":"1 to 0..many"}
  - {"from":"ApiResource","to":"ApiScope","cardinality":"1 to 0..many"}
  - {"from":"User","to":"AdminRoleGrant","cardinality":"1 to 0..many in the tenant"}
  - {"from":"User","to":"Session","cardinality":"1 to 0..many in the tenant"}
  - {"from":"User","to":"Grant","cardinality":"1 to 0..many in the tenant"}
  - {"from":"Application","to":"Grant","cardinality":"1 to 0..many"}
  - {"from":"Grant","to":"Token","cardinality":"1 to 0..many"}
  - {"from":"Application","to":"AuthorizationRequest","cardinality":"0..1 bound application per request"}
```

The tenant catalog owns routing. Identity owns the local account, AdminPermissions the registration grant, and ClientRegistry the app and sample API policy. Authorization owns requests, grants, issuance records, and sessions. Audit owns the sanitized record schema.

## Sources

- [Domain component catalogue](../../../inception/domain-design/components.md)
- [Approved requirements](../../../inception/requirements-analysis/requirements.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
