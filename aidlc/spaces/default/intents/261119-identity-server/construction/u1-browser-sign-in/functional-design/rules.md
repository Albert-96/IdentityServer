# Browser Sign-in Rules

```yaml
rules:
  - id: BR1.1
    statement: "Authorize test client registration"
    category: authorization
    applies_to: "Application and AdminRoleGrant"
    trigger: "Registration submit"
    logic: "If the active admin and permission belong to the resolved tenant, authorize the registration. Qualify every registration and policy lookup by the same tenant."
    violation_behaviour: "Deny the operation without changing either tenant."
    source: [FR17, FR26]
  - id: BR1.2
    statement: "Validate and commit a confidential registration"
    category: validation
    applies_to: "Application"
    trigger: "Authorized registration submit"
    logic: "If the confidential application has separate valid absolute sign-in and post-logout URI entries, an approved authorization-code grant and same-tenant scopes, commit its registration and protected secret verifier. Reject duplicate client identifiers in the same tenant. A request retry must reconcile the existing registration before requesting another secret."
    violation_behaviour: "Return field-specific errors or conflict. Preserve saved state and retain non-secret values for correction."
    source: [FR17, FR18, NFR1]
  - id: BR2.1
    statement: "Resolve the sign-in tenant in order"
    category: policy
    applies_to: "AuthorizationRequest and TenantRecord"
    trigger: "Start or continue discovery"
    logic: "If a valid authorized-request tenant hint resolves one active organization, use it. Otherwise use the unique active match for a normalized email domain. Otherwise ask for the organization code. Keep the browser flow bound to that result and check the registration in that tenant."
    violation_behaviour: "Use neutral discovery feedback and ask for the next applicable input. Fail closed if the catalog cannot be verified."
    source: [FR2]
  - id: BR2.2
    statement: "Verify tenant-local credentials and membership"
    category: authorization
    applies_to: "User and Session"
    trigger: "Credential submission"
    logic: "If the client is allowed in the resolved tenant and an active local user in that tenant proves their credential and membership, establish or reuse a session for the same tenant and subject. Treat the project’s configured sign-in limits as prerequisites."
    violation_behaviour: "Use the same neutral denial for invalid credentials and missing membership. A failure issues no session, code, or tokens."
    source: [FR2, FR5, NFR1]
  - id: BR2.3
    statement: "Bind the authorization code to the browser request"
    category: constraint
    applies_to: "AuthorizationRequest and Grant"
    trigger: "Request validation and code issuance"
    logic: "If response type, exact registered redirect, scopes and S256 PKCE challenge pass validation, bind the short-lived code to the tenant, client, user session, redirect and challenge. Preserve state to the trusted client. Apply the configured consent policy."
    violation_behaviour: "Reject invalid inputs without redirecting to an untrusted destination."
    source: [FR15.1, FR17, FR23, NFR1]
  - id: BR2.4
    statement: "Redeem the code once and issue tenant-bound tokens"
    category: authorization
    applies_to: "AuthorizationRequest, Grant and Token"
    trigger: "Authorization-code token request"
    logic: "If the current tenant-bound client authenticates and the unexpired unused code, client, redirect and verifier match the stored context, atomically consume the code and commit its issuance. Use the shared issuer, expected audience and authorized scope policy. Include tenant_id in access and ID tokens. Use the approved defaults of ten minutes."
    violation_behaviour: "Reject mismatched, expired or already-used requests without issuing tokens. A concurrent second redemption cannot issue another set."
    source: [FR1, FR13, FR15.1, FR20, FR21, NFR1]
  - id: BR3.1
    statement: "Authorize the sample resource only for its expected tenant"
    category: authorization
    applies_to: "ApiResource and signed access token"
    trigger: "Sample API request"
    logic: "If the signed access token passes issuer, audience, signature and expiry checks and has the expected tenant and scope, authorize the resource. Supply expected tenant from trusted API context."
    violation_behaviour: "Return an authentication failure for an invalid access token or deny the operation for insufficient scope or a different tenant. An ID token does not authorize the API."
    source: [FR1, FR15.1, FR25]
  - id: BR3.2
    statement: "Share usable sessions across replicas"
    category: policy
    applies_to: "Session"
    trigger: "Authenticated browser request on any replica"
    logic: "If replicas belong to the same deployment, use its shared protected key material and shared session state. Check current session status, tenant, subject and expiry before granting access."
    violation_behaviour: "Treat unverified or unavailable session state as an authentication failure or safe service error. Separate deployment environments use isolated state."
    source: [FR24, NFR4]
  - id: BR4.1
    statement: "Expose accessible sign-in and validation states"
    category: policy
    applies_to: "Organization and credentials screens"
    trigger: "Render, validate or advance the form"
    logic: "If a form is submitted, validate inputs on the trusted side and render labeled inline errors plus a focused summary when appropriate. Make progress and outcomes perceivable with keyboard and assistive technology."
    violation_behaviour: "Keep non-secret correction inputs, clear the password on denial, and leave focus at a useful recovery action."
    source: [FR28, NFR8]
  - id: BR4.2
    statement: "Scope authorization export and erasure to the approved subject"
    category: authorization
    applies_to: "Grant and Token"
    trigger: "Verified privacy request"
    logic: "If an authorized privacy request identifies a tenant and subject exactly, export permitted metadata or erase matching persisted records according to the applicable policy. Use the same request identifier across recoverable steps."
    violation_behaviour: "Reject a scope mismatch and leave other tenants untouched. Return recovery status if any required step remains."
    source: [FR14, NFR6]
  - id: BR5.1
    statement: "Limit Tier 2 event fields by event type"
    category: policy
    applies_to: "AuditEvent"
    trigger: "Credential outcome or registration change"
    logic: "If a sign-in or registration operation emits an event, include its approved outcome, timestamp and trace identifier. Include tenant and opaque actor when applicable. Include method and safe reason for authentication and action and object information for administrative events."
    violation_behaviour: "Reject disallowed payloads. Omit the actor for an unknown sign-in. Never include raw login input, credentials or tokens."
    source: [FR27, NFR5]
  - id: BR5.2
    statement: "Report audit submission outcomes under a stable event ID"
    category: policy
    applies_to: "AuditEvent"
    trigger: "Audit submission or known delivery failure"
    logic: "If an operation produces a Tier 2 event, use its stable event identifier and record the submission result. Retain a recovery signal under the same identity if a retryable failure occurs."
    violation_behaviour: "Surface a failed submission. The first slice exercises this producer contract. Collector reconciliation and durable receiver deduplication are outside this unit."
    source: [FR27, NFR5]
```

## Rules summary

| Rule | Purpose | Category |
|---|---|---|
| BR1.1 | Authorize test client registration | authorization |
| BR1.2 | Validate and commit a confidential registration | validation |
| BR2.1 | Resolve the sign-in tenant in order | policy |
| BR2.2 | Verify tenant-local credentials and membership | authorization |
| BR2.3 | Bind the authorization code to the browser request | constraint |
| BR2.4 | Redeem the code once and issue tenant-bound tokens | authorization |
| BR3.1 | Authorize the sample resource only for its expected tenant | authorization |
| BR3.2 | Share usable sessions across replicas | policy |
| BR4.1 | Expose accessible sign-in and validation states | policy |
| BR4.2 | Scope authorization export and erasure to the approved subject | authorization |
| BR5.1 | Limit Tier 2 event fields by event type | policy |
| BR5.2 | Report audit submission outcomes under a stable event ID | policy |

## Sources

- [Approved requirements](../../../inception/requirements-analysis/requirements.md)
- [Approved stories](../../../inception/user-stories/stories.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
