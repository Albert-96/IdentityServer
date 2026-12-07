# U2 Entity Model

```yaml
entities:
  - name: User
    owner: Identity
    attributes:
      TenantId: {type: identifier, required: true, reference: TenantRecord}
      UserId: {type: identifier, required: true}
      Email: {type: mailbox, required: false}
      AccountKind: {type: enum, allowed: [human, platform_support], required: true}
      Status: {type: enum, allowed: [invited, active, disabled], required: true}
      CredentialVersion: {type: monotonic_version, required: true}
      LockoutUntil: {type: UTCInstant, required: false}
    constraints: ["TenantId and UserId identify an account", "A human account requires an email, unique within that tenant", "Lockout applies to the local credential path"]
    relationships: ["TenantRecord 1 -> many User", "User 1 -> many Authenticator", "User 1 -> many UserLogin", "User 1 -> many AccountProof", "User 1 -> many PrivacyRequest"]
  - name: Invitation
    owner: Identity
    attributes:
      TenantId: {type: identifier, required: true, reference: TenantRecord}
      InvitationId: {type: identifier, required: true}
      InviteeEmail: {type: mailbox, required: true}
      Status: {type: enum, allowed: [pending, redeemed, cancelled, expired], required: true}
      ExpiresAt: {type: UTCInstant, required: true}
      ProofVerifier: {type: protected_verifier, required: true}
      RedeemedUserId: {type: identifier, required: false, reference: User}
    constraints: ["An invitation is redeemable once and only in its issuing tenant", "An invitation and its resulting user refer to the same tenant"]
    relationships: ["TenantRecord 1 -> many Invitation", "Invitation many -> 0..1 User"]
  - name: TenantIdentityProvider
    owner: Identity
    attributes:
      TenantId: {type: identifier, required: true, reference: TenantRecord}
      ProviderId: {type: identifier, required: true}
      Authority: {type: approved_issuer, required: true}
      ClientId: {type: identifier, required: true}
      SecretReference: {type: protected_reference, required: false}
      ClaimMapping: {type: validated_mapping, required: true}
      Status: {type: enum, allowed: [enabled, disabled], required: true}
    constraints: ["Provider configuration is resolved within the current tenant", "Only the approved authority and destinations can serve the configured provider"]
    relationships: ["TenantRecord 1 -> many TenantIdentityProvider"]
  - name: UserLogin
    owner: Identity
    attributes:
      LoginId: {type: identifier, required: true}
      TenantId: {type: identifier, required: true, reference: TenantRecord}
      UserId: {type: identifier, required: true, reference: User}
      ProviderId: {type: identifier, required: true, reference: TenantIdentityProvider}
      ValidatedIssuer: {type: approved_issuer, required: true}
      ExternalSubject: {type: opaque_subject, required: true}
    constraints: ["TenantId, ValidatedIssuer and ExternalSubject are unique together", "The provider and linked user are in the same tenant"]
    relationships: ["TenantIdentityProvider 1 -> many UserLogin", "User 1 -> many UserLogin"]
  - name: Authenticator
    owner: Identity
    attributes:
      TenantId: {type: identifier, required: true, reference: TenantRecord}
      AuthenticatorId: {type: identifier, required: true}
      UserId: {type: identifier, required: true, reference: User}
      Method: {type: enum, allowed: [password, totp, recovery_code, passkey], required: true}
      Status: {type: enum, allowed: [pending, enrolled, consumed, revoked], required: true}
      ProtectedMaterial: {type: method_specific_material, required: true}
    constraints: ["Each authenticator belongs to one user and tenant", "Consumption of each recovery code is atomic", "Credentialless support users cannot enroll"]
    relationships: ["User 1 -> many Authenticator"]
  - name: AccountProof
    owner: Identity
    attributes:
      TenantId: {type: identifier, required: true, reference: TenantRecord}
      UserId: {type: identifier, required: true, reference: User}
      OperationId: {type: identifier, required: true}
      Purpose: {type: enum, allowed: [reset_password, confirm_old_email, confirm_new_email, confirm_factor_enrollment], required: true}
      ExpiresAt: {type: UTCInstant, required: true}
      Status: {type: enum, allowed: [pending, consumed, expired, superseded], required: true}
    constraints: ["A proof is tied to the exact operation, purpose and pending value", "Email change requires both confirmations on the same operation"]
    relationships: ["User 1 -> many AccountProof"]
  - name: PrivacyRequest
    owner: Identity
    attributes:
      TenantId: {type: identifier, required: true, reference: TenantRecord}
      RequestId: {type: identifier, required: true}
      SubjectId: {type: opaque_subject, required: true}
      Operation: {type: enum, allowed: [export, erase], required: true}
      PolicyVersion: {type: reference, required: false}
      Status: {type: enum, allowed: [received, verified, processing, retry_required, complete, declined], required: true}
      StoreProgress: {type: request_scoped_steps, required: true}
    constraints: ["Execution requires verified authorization and a resolved policy", "The receipt and retry identity survive deletion of the subject record under the applicable policy"]
    relationships: ["TenantRecord 1 -> many PrivacyRequest", "SubjectId binds each request to one subject within its tenant"]
  - name: Session
    owner: Authorization
    attributes:
      TenantId: {type: identifier, required: true, reference: TenantRecord}
      SessionId: {type: identifier, required: true}
      UserId: {type: identifier, required: true, reference: User}
      AuthenticatedAt: {type: UTCInstant, required: true}
      Assurance: {type: verified_authentication_context, required: true}
      IdleExpiresAt: {type: UTCInstant, required: true}
      AbsoluteExpiresAt: {type: UTCInstant, required: true}
      Status: {type: enum, allowed: [active, ended, expired], required: true}
    constraints: ["Idle renewal is bounded by absolute expiry", "An ended or expired session cannot be renewed"]
    relationships: ["User 1 -> many Session", "Session 1 -> many RefreshTokenFamily"]
  - name: Consent
    owner: Authorization
    attributes:
      TenantId: {type: identifier, required: true, reference: TenantRecord}
      GrantId: {type: identifier, required: true}
      UserId: {type: identifier, required: true, reference: User}
      RegisteredClientId: {type: identifier, required: true, reference: ClientRegistration}
      GrantedScopes: {type: set_of_scope_identifiers, required: true}
      Status: {type: enum, allowed: [granted, revoked], required: true}
    constraints: ["The registration, scopes, user and grant all belong to the resolved tenant", "Reauthorization creates a fresh grant after revocation"]
    relationships: ["User 1 -> many Consent", "ClientRegistration 1 -> many Consent"]
```

Identity owns the records needed to verify users, invitations, credentials and privacy requests. Authorization owns sessions, consent and refresh state. Tenant and ClientRegistry supply the owning tenant and registered client configuration. These records extend the existing host data model and its tenant/subject scoping.
