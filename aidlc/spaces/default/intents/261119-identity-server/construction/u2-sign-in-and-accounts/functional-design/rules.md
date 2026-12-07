# U2 Business Rules

```yaml
rules:
  - id: BR1.1
    statement: "Tenant-bound password and lockout"
    category: validation
    applies_to: "Local human credentials"
    trigger: "Sign-in or local password write"
    logic: "Apply tenant password length and breached-password rules on writes and update the tenant-account failure counter atomically on sign-in. Keep an active lockout across replicas until its deadline or authorized unlock."
    violation_behavior: "Return neutral sign-in denial and keep the current credential on rejected writes."
    source: [FR5, NFR1]
  - id: BR1.2
    statement: "Tenant and client assurance"
    category: authorization
    applies_to: "Pending browser sign-in"
    trigger: "Authorization or second-factor submission"
    logic: "Use the stronger applicable tenant and client policy. Check enrolled TOTP and consumed-code state under the same tenant and account. A code already accepted for a TOTP time window cannot satisfy a second challenge under the same authenticator."
    violation_behavior: "Keep sign-in pending or require another valid method without upgrading the session."
    source: [FR6, FR8]
  - id: BR1.3
    statement: "Single-use recovery code"
    category: constraint
    applies_to: "Recovery codes"
    trigger: "Second-factor submission"
    logic: "Verify the presented unused code and atomically consume it in the current tenant and account before crediting the challenge."
    violation_behavior: "Reject an invalid or spent code and grant no assurance."
    source: [FR6]
  - id: BR1.4
    statement: "Passkey verification"
    category: authorization
    applies_to: "Enrolled passkey"
    trigger: "Passwordless sign-in or step-up"
    logic: "Bind the one-time challenge to the relying party and sign-in transaction. Use the resolved credential owner, verify required user verification and enforce current tenant membership. Credit only the assurance proven by this method and supported by policy."
    violation_behavior: "Reject an invalid, expired or mismatched assertion and create no session."
    source: [FR7, FR8]
  - id: BR1.5
    statement: "Fresh authentication"
    category: authorization
    applies_to: "Issuer session and OIDC request"
    trigger: "Session reuse"
    logic: "Compare the last actual authentication time and verified assurance with the client request and current policy. Prompt for a fresh authentication when max_age requires it. A cookie renewal alone preserves the authentication time."
    violation_behavior: "Withhold authorization until the requirement is met or return the applicable protocol outcome."
    source: [FR8, FR24]
  - id: BR1.6
    statement: "Tenant-scoped external identity"
    category: authorization
    applies_to: "TenantIdentityProvider and UserLogin"
    trigger: "Federation callback or authenticated link"
    logic: "Apply C06 provider and outbound policy. Bind the validated issuer and subject to the selected tenant. Match a returning user by tenant, issuer and subject. For an existing unlinked account require an authenticated linking flow, with recent proof of account control and proof of external identity."
    violation_behavior: "Reject mismatched, conflicting, disabled or unapproved links and preserve existing account ownership."
    source: [FR9, NFR1]
  - id: BR2.1
    statement: "Invite-only onboarding"
    category: constraint
    applies_to: "Invitation and human account"
    trigger: "Invite redemption"
    logic: "Require a valid unexpired single-use invitation for the issuing tenant. Direct activation establishes a local credential. Federated activation requires the invitee to have set up their credential at the external IdP and to complete sign-in there. Validate a trusted invitee match in addition to the invitation, then commit the user or invited account activation, identity binding and invite consumption together."
    violation_behavior: "Keep the account unchanged and provide a neutral recovery path when the invitation, provider result or ownership check fails."
    source: [FR9, FR10]
  - id: BR2.2
    statement: "Protected password reset"
    category: authorization
    applies_to: "Local password and account proofs"
    trigger: "Reset request or completion"
    logic: "Respond neutrally to initiation. Complete only after verifying a tenant-scoped single-use email proof and passing local password policy. Revoke associated sessions and refresh families after a successful recovery and enforce the resulting credential state before reporting success."
    violation_behavior: "Reject invalid proof or disallowed accounts. External password reset is handled by the external IdP."
    source: [FR5, FR11, FR24]
  - id: BR2.3
    statement: "Both email addresses confirm"
    category: constraint
    applies_to: "Pending email change"
    trigger: "Confirmation or commit"
    logic: "Require a recently authenticated account owner, distinct purpose-bound proofs for both addresses, and tenant-scoped address uniqueness at commit. Keep the old address until both confirmations succeed for the same operation."
    violation_behavior: "Expire or supersede the pending operation without altering the current address."
    source: [FR11]
  - id: BR2.4
    statement: "Authenticated account operations"
    category: authorization
    applies_to: "Profile and factor changes"
    trigger: "Profile update or authenticator enrollment/removal"
    logic: "Check owner and tenant on every operation. Require recent authentication for credential and MFA changes and proof of the new authenticator before enrolment. Validate that the remaining credential and factor set can satisfy required policy."
    violation_behavior: "Deny stale or unauthorized operations. Credentialless support users cannot use these operations."
    source: [FR6, FR7, FR11, FR30]
  - id: BR2.5
    statement: "Accessible account screens and replaceable delivery"
    category: policy
    applies_to: "Account experience and outbound messages"
    trigger: "Render a form or submit an action message"
    logic: "Provide accessible English screens ready for translation and preserve safe fields after validation. Route outbound messages through the configured C06 adapter with a stable delivery identity and the minimum required payload."
    violation_behavior: "Give a recoverable user state without exposing recipients or raw links in diagnostics. Surface uncertain delivery for reconciliation."
    source: [FR28, NFR8]
  - id: BR3.1
    statement: "Consent uses tenant registration"
    category: authorization
    applies_to: "Authorization and consent"
    trigger: "Scope approval"
    logic: "Resolve first-party exemption and scope rules from the registration in the current tenant. Obtain consent for third-party clients and require a prompt for first-party clients unless the tenant permits exemption."
    violation_behavior: "Deny unapproved scopes and do not issue authorization if required consent is declined or unavailable."
    source: [FR19, FR23]
  - id: BR3.2
    statement: "Grant revocation"
    category: constraint
    applies_to: "User consent grant"
    trigger: "List or revoke"
    logic: "Return only grants for the current tenant and subject. Mark an owned grant revoked and prevent further refresh under that grant. Keep repeated revocation idempotent."
    violation_behavior: "Deny cross-tenant or cross-subject access and retain unrelated grants."
    source: [FR23, FR24]
  - id: BR3.3
    statement: "Session revocation and expiry"
    category: constraint
    applies_to: "Issuer session and linked refresh families"
    trigger: "Session use, remote revocation, or RP logout"
    logic: "Check both expiry bounds on every reuse and cap sliding renewal at absolute expiry. End the selected owned session and invalidate its linked refresh families. Enforce the ended state across replicas and preserve unrelated sessions."
    violation_behavior: "Require fresh sign-in for expired or invalid sessions and fail closed when required state is unavailable."
    source: [FR24, NFR4]
  - id: BR3.4
    statement: "Revocation visibility"
    category: policy
    applies_to: "Authorization records"
    trigger: "Revocation completion"
    logic: "Publish the revoked grant or session state to the shared Authorization boundary. Refresh validation observes revocation. Offline JWT checks continue through token expiry. U3 owns opaque-token introspection against the recorded state."
    violation_behavior: "Expose a failed or pending mutation until revocation is effective. The first release has no logout push notifications."
    source: [FR20, FR23, FR24]
  - id: BR4.1
    statement: "Verified privacy workflow"
    category: authorization
    applies_to: "PrivacyRequest and subject records"
    trigger: "Authorize, execute or retry an export or erasure"
    logic: "Verify requester, subject and tenant scope and resolve the approved policy before processing. Export only permitted fields. Coordinate Identity and C09 Authorization actions with the same request identity and tenant/subject scope. Retain only records and receipt data required by the policy."
    violation_behavior: "Keep incomplete work retryable, return no partial export as complete and avoid touching unrelated records."
    source: [FR14, NFR6]
  - id: BR5.1
    statement: "Sanitized account audit"
    category: policy
    applies_to: "U2 security events"
    trigger: "Sign-in, MFA change or revocation outcome"
    logic: "Use C10 with a stable event ID and approved opaque identifiers, action or method, outcome, safe reason where applicable, UTC time and trace. Omit unknown actor IDs and exclude credentials and identifying input."
    violation_behavior: "Surface a submission failure without sending raw provider data or substituting a new event ID."
    source: [FR27, NFR5]
```

## Rules summary

| Rule | Decision | Requirements |
| --- | --- | --- |
| BR1.1 | Tenant-bound password and lockout | FR5, NFR1 |
| BR1.2 | Tenant and client assurance | FR6, FR8 |
| BR1.3 | Single-use recovery code | FR6 |
| BR1.4 | Passkey verification | FR7, FR8 |
| BR1.5 | Fresh authentication | FR8, FR24 |
| BR1.6 | Tenant-scoped external identity | FR9, NFR1 |
| BR2.1 | Invite-only onboarding | FR9, FR10 |
| BR2.2 | Protected password reset | FR5, FR11, FR24 |
| BR2.3 | Both email addresses confirm | FR11 |
| BR2.4 | Authenticated account operations | FR6, FR7, FR11, FR30 |
| BR2.5 | Accessible account screens and replaceable delivery | FR28, NFR8 |
| BR3.1 | Consent uses tenant registration | FR19, FR23 |
| BR3.2 | Grant revocation | FR23, FR24 |
| BR3.3 | Session revocation and expiry | FR24, NFR4 |
| BR3.4 | Revocation visibility | FR20, FR23, FR24 |
| BR4.1 | Verified privacy workflow | FR14, NFR6 |
| BR5.1 | Sanitized account audit | FR27, NFR5 |
