# U3 Entity Model

```yaml
entities:
  - name: ClientRegistration
    owner: ClientRegistry
    attributes: [TenantId, ClientId, Profile, EnabledGrants, RedirectUris, AllowedScopes, AllowedAudiences, AuthenticationMethod, ProofPolicy, PolicyVersion]
    constraints: ["Unique tenant and client pair. Public clients lack a shared secret. Owns many ClientCredential records."]
  - name: ClientCredential
    owner: ClientRegistry
    attributes: [TenantId, ClientId, CredentialId, VerificationMaterial, Status, ActivatesAt, ExpiresAt]
    constraints: ["Store a hash for shared secrets. Restrict public verification keys to the approved registration. One registration owns each credential."]
  - name: ApiResourcePolicy
    owner: ClientRegistry
    attributes: [TenantId, Audience, ScopeAllowList, ClaimsByScope, AllowedTokenFormat, ProofPolicy]
    constraints: ["Resolve scope and audience in the same tenant as the client. Never weaken API policy through client choice."]
  - name: Grant
    owner: Authorization
    attributes: [TenantId, GrantId, ClientId, UserSubject, SessionId, AllowedScopes, Audience, Status]
    constraints: ["The U2 grant remains authoritative for consent and revocation. One grant can bind multiple token records or refresh families."]
  - name: ProtocolTransaction
    owner: Authorization
    attributes: [TenantId, TransactionId, ClientId, Kind, Scope, Audience, Status, ExpiresAt, ProofBinding]
    constraints: ["PAR and device state belong to the requesting tenant and client. Bind user and session only after verification."]
  - name: TokenRecord
    owner: Authorization
    attributes: [TenantId, TokenId, ClientId, SubjectKind, SubjectId, GrantId, SessionId, FamilyId, Audience, Format, ProofBinding, Status, ExpiresAt]
    constraints: ["Distinguish user and service subjects. Persist user-bound records through the shared C09 contract."]
  - name: RefreshFamily
    owner: Authorization
    attributes: [TenantId, FamilyId, GrantId, ClientId, CurrentGeneration, ProofBinding, SlidingExpiry, AbsoluteExpiry, Status]
    constraints: ["Only one current generation. Its scope, audience, tenant and subject derive from the authorization."]
  - name: SigningKeyVersion
    owner: Authorization
    attributes: [KeyId, Algorithm, PublicMaterial, SigningKeyReference, Status, PublishedAt, ActivatedAt, RetireAfter]
    constraints: ["Publish public verification material before activation. Restrict private signing material to authorized issuer operation."]
```

ClientRegistry owns policy and credential records. Authorization owns protocol state, grants, tokens, refresh families and signing-key lifecycle. Reuse the tenant identity and session contracts from U1 and U2.
