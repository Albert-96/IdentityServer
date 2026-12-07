# U2 Functional Design — Sign-in and Account Management

U2 extends the U1 issuer and tenant-bound account experience in the shared Identity Server host. It implements the U2 portions of US2.2–US2.5, US3.1, US3.3–US3.5 and US5.5 from [Approved user stories](../../../inception/user-stories/stories.md). Public self-registration (US3.2) is deferred.

## Entity relationships

```mermaid
erDiagram
    TENANT_RECORD ||--o{ USER : owns
    TENANT_RECORD ||--o{ INVITATION : issues
    TENANT_RECORD ||--o{ TENANT_IDENTITY_PROVIDER : configures
    USER |o..o{ INVITATION : activates
    USER ||--o{ AUTHENTICATOR : registers
    USER ||--o{ USER_LOGIN : links
    TENANT_IDENTITY_PROVIDER ||--o{ USER_LOGIN : authenticates
    USER ||--o{ ACCOUNT_PROOF : verifies
    USER ||--o{ SESSION : establishes
    SESSION ||--o{ REFRESH_TOKEN_FAMILY : binds
    USER ||--o{ CONSENT : grants
    CLIENT_REGISTRATION ||--o{ CONSENT : receives
    TENANT_RECORD ||--o{ PRIVACY_REQUEST : governs
```

Text fallback. A tenant owns users, invitations, providers and privacy requests. A redeemed invitation points to the resulting user. A user can have several authenticators, linked external identities, account proofs, sessions and consent grants. A provider supplies linked identities, a session binds refresh-token families, and each consent grant belongs to a tenant-specific client registration. Privacy requests carry the tenant and opaque subject for the approved operations.

## Workflows

### 1. Resolve the tenant and authenticate

1. Use the U1 tenant resolution and authorization transaction. Use C04 for the active tenant and storage route and C01 for the exact client, redirect and protocol binding.
2. For local sign-in, verify current tenant membership and the local credential, and apply BR1.1 using the shared account lockout state. Reject unknown, disabled, wrong-tenant and credentialless support identities with neutral messages on the public surface. Permit only an authorized unlock of the affected tenant account.
3. For a returning federated sign-in, select a configured provider in the resolved tenant and bind its callback to the sign-in transaction. Accept only the validated tenant, issuer and external subject tuple. An email match alone cannot link to an established account. For a new link to an established account, require a signed-in account owner, recent step-up or reauthentication, and a fresh external sign-in. A provider identity already linked to another account is a conflict.
4. For passkeys, verify the enrolled credential and its current tenant membership with a bound challenge. TOTP or a single-use recovery code can satisfy a required second factor. A challenge is consumed once. Keep the authorization transaction pending until the session meets both tenant policy and the client's supported assurance and freshness requests. A stronger session is established only after successful authentication.
5. If authentication fails at the provider or a dependency times out, offer a fresh transaction. Preserve the validated return context while it remains usable and do not create or upgrade a session on a failed step. Submit a sanitized authentication outcome.

### 2. Activate by invitation

1. An authorized onboarding operation supplies a tenant and invitee, and creates a pending invitation with a single-use proof and expiry. Use the configured message adapter and track delivery by its stable identity. Delivery acceptance is distinct from redemption.
2. Resolve the issuer's pending invitation before offering setup. Bind the selected branch to the same invitation and tenant. In direct activation, the invitee sets a password in Identity Server and meets local password policy. In federated activation, the invitee sets up their password at their organization's external IdP and completes sign-in there. Identity Server handles the validated callback and creates the tenant account without requiring a local password for that branch.
3. Before creating or activating the tenant account, verify that the invitation is still pending and that the validated identity corresponds to the intended invitee. For the federated branch require a trusted, tenant-configured claim mapping with verified correspondence to the invitee. Missing or mismatched proof returns a neutral error and leaves the invitation pending until expiry or authorized cancellation.
4. Commit account creation or activation, membership, any provider link, and invite consumption as one Identity operation. A concurrent request cannot create a second account or link. An expiry or prior redemption presents the retry or contact-admin path. A retry after lost acknowledgement reconciles the committed invitation and requires normal sign-in to establish a new browser session.
5. Apply ordinary tenant and client assurance before issuing authorization. The external IdP owns credential setup and recovery. Identity Server does not collect the external password or infer that password setup occurred from an untrusted claim.

### 3. Manage or recover an account

1. Check owner, tenant and current account status on each request. Show profile, configured authentication methods and session information permitted to the current user. Use recent authentication for a sensitive change.
2. For a local password reset, return the same initiation response for known and unknown inputs. Atomically consume the matching valid email proof and apply the current password policy. Make previous session and refresh state unusable through the shared authorization boundary before reporting recovery complete. If revocation is interrupted, keep recovery pending and resume the same operation.
3. For email changes, send separate purpose-bound proofs to the old and new address. Apply both to the same pending change. Check that the destination is still available in the tenant, then commit. New requests supersede older pending values. A failed confirmation keeps the old address.
4. For factor changes, verify the matching enrollment challenge before activation. Preserve policy-compliant access when removing a factor. When regenerating recovery codes, revoke the old set before presenting the new set. Show new codes once. Use an authorized recovery code or an existing viable method to authenticate again.
5. For outbound messages and provider errors, follow C06 retry rules. Show an accessible pending, confirmed, failed or expired state as appropriate. Exclude submitted passwords, codes, links and external claims from operational responses and audit.

### 4. Consent, sessions and revocation

1. Resolve requested scopes and client rules from the registration in the current tenant. Evaluate first-party exemptions locally to that registration. Present the organization, client and scopes for any required consent. Denial ends that authorization attempt without advancing token issuance.
2. List the current tenant user's grants and sessions. On revoke, check ownership again and record the operation idempotently. Revoking a grant disables refresh under that grant. Revoking a session, including RP-initiated logout, ends it and invalidates its linked refresh families. Preserve unrelated grants and sessions.
3. On RP logout, allow return only to the independently registered post-logout address when authorized by C01. On browser session reuse, validate active status and both time bounds, and cap idle-window renewal at the absolute boundary. Preserve the actual authentication time for freshness decisions.
4. Use a persisted end or revoke state before reporting success and make that state visible to subsequent refresh checks. Offline validation of an already issued JWT can continue until its expiry. U3 owns the opaque-token introspection check against this state.

### 5. Verify and process personal-data requests

1. Authorize the request against its tenant and subject. Verify authority before listing or modifying any data. Bind execution to the accepted retention and export policy, and route unresolved policy or verification cases to the authorized operator.
2. For export, project permitted Identity fields and use C09 for Authorization data. Deliver through an authorized channel and exclude usable credentials and unrelated tenant or subject records. A partial attempt remains pending.
3. For erasure, secure the affected account against new user-bound writes, coordinate session and grant ending, and complete tracked steps in Identity and C09 Authorization using the request identity. Resume only unfinished steps after failure and apply the policy for retained records. Keep the minimally scoped receipt separately so retries can complete after the account is erased.
4. Report completion only once both stores reach their applicable terminal states. Exercise a same-identifier record in a different tenant and verify that it is untouched. U3 verifies records from additional OAuth flows under C09, and U6 verifies the assembled workflow.

## State transitions

| Record | Allowed transitions and boundary conditions |
| --- | --- |
| Invitation | Pending → redeemed after atomic activation. Pending → cancelled or expired. Terminal states cannot activate a new account. |
| Account | Invited → active on redemption. Active → disabled by authorized administration. Lockout is a timed local credential control on an active account. Authorized unlock clears that lockout. |
| Sign-in | Started → primary verified → assurance satisfied → session active. Policy may permit the first verified method to satisfy assurance. Expiry, cancellation or rejection creates no session. |
| Authenticator | Pending → enrolled on verified setup. Enrolled → revoked. Enrolled recovery code → consumed once. |
| Account proof | Pending → consumed, expired or superseded. Password or email change completes only after the required proof set commits. |
| Consent | Granted → revoked. New consent creates a new grant. |
| Session | Active → ended or expired. Activity can extend the idle window only while active and below absolute expiry. |
| Privacy request | Received → verified or declined. Verified → processing. Processing → complete or retry required. Retry required → processing for the same request. |

## Rules summary

| Workflow | Rules |
| --- | --- |
| Credentials, factors, federation and freshness | BR1.1–BR1.6 |
| Invitation, account changes and messages | BR2.1–BR2.5 |
| Consent, session lifetime and revocation | BR3.1–BR3.4 |
| Verified export and erasure | BR4.1 |
| Account audit | BR5.1 |

## Boundaries and verification

- Preserve U1's shared issuer, tenant routing and session continuity contracts. U2 owns account operations and U4 owns the tenant administration surfaces that call them. Test admin-only invite and unlock behavior with a scoped caller and a different tenant.
- Exercise local invite activation and federation-only activation through a seeded tenant and test IdP. Include a disabled provider, an expired invite, mismatched invitee, simultaneous redemption, and an existing account reached by an unlinked provider identity.
- Exercise local and federated return sign-in, neutral denial, password policy and lockout, passkey verification, recovery-code reuse rejection, stale session and step-up, both email confirmations, delivery outage, cross-tenant grants and revocation, and resumable export/erasure.
- Submit U2 events through C10. U5 owns collector delivery and external log access. U2 checks the audit payload shape and verifies that raw login input and sensitive action links are absent. The wider rollout verifies the receiving store and approved data retention.

## Sources

- [U2 unit scope](../../../inception/units-generation/unit-of-work.md), [story ownership](../../../inception/units-generation/unit-of-work-story-map.md), and [approved requirements](../../../inception/requirements-analysis/requirements.md)
- [Domain components](../../../inception/domain-design/components.md) and [approved contracts](../../../inception/contract-design/contract-summary.md)
- [Federated activation decision](functional-design-questions.md), [entity model](entities.md), [business rules](rules.md), and [acceptance traceability](traceability.json)
