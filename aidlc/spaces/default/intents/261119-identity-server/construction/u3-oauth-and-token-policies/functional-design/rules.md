# U3 Business Rules

```yaml
rules:
  - id: BR1.1
    statement: "Tenant registration and public code flow"
    category: authorization
    applies_to: "Tenant registration and public code flow"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Resolve the trusted tenant and enabled client profile. Public SPA and mobile profiles require exact registered callbacks and S256 PKCE. Check the transaction binding and consume codes once."
    violation_behavior: "Deny invalid records and issue no token."
    source: [FR15.2, FR15.3, FR25]
  - id: BR1.2
    statement: "Service principal"
    category: authorization
    applies_to: "Service principal"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Issue access only for the authenticated confidential service client and allowed audience and scopes. Use an opaque tenant-scoped client principal as subject. Keep human identity claims, ID tokens and user refresh sessions out of this grant."
    violation_behavior: "Reject invalid credentials or unapproved scope or resource."
    source: [FR13, FR15.4, FR19]
  - id: BR1.3
    statement: "Device approval and polling"
    category: constraint
    applies_to: "Device approval and polling"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Bind the device transaction to its tenant and client. An authorized user approves or denies the exact transaction on the verification surface. Honor expiry and polling intervals. Exchange an approved transaction once."
    violation_behavior: "Return the applicable pending, slow-down, denied or expired outcome."
    source: [FR15.5]
  - id: BR2.1
    statement: "Policy-gated protocol options"
    category: policy
    applies_to: "Policy-gated protocol options"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Advertise active endpoint capabilities. Enforce client-specific eligibility for signed assertions, pushed requests, exchange and DPoP. Validate the asserted identity, intended endpoint, expiration and single-use constraints. Treat pushed references as client-bound."
    violation_behavior: "Deny unauthorized options and reject invalid requirements before token issuance."
    source: [FR16, FR18]
  - id: BR2.2
    statement: "Separate general exchange"
    category: authorization
    applies_to: "Separate general exchange"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Allow only the configured authenticated client, source token, target resource and policy. Keep the exchanged permissions within the original and requested authorization. General exchange cannot create an employee support token or select a Platform Support principal."
    violation_behavior: "Deny invalid source, audience, delegation or privilege escalation."
    source: [FR16, FR30]
  - id: BR2.3
    statement: "DPoP and token binding"
    category: authorization
    applies_to: "DPoP and token binding"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "When opted in, validate proof under the approved standard and bind issuance and resource use to the same key. Fail closed if required proof validation is unavailable. Defer mutual TLS for this release."
    violation_behavior: "Reject missing, stale, reused or mismatched proof as required by the protocol."
    source: [FR16, FR25]
  - id: BR2.4
    statement: "Credential overlap"
    category: policy
    applies_to: "Credential overlap"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Separate registration metadata from protected verification material. Rotate a secret using the authorized tenant-scoped operation, preserve approved predecessor overlap and expose only safe metadata afterward."
    violation_behavior: "Reject stale or conflicting operations. Follow C02 recovery for ambiguous results."
    source: [FR18]
  - id: BR3.1
    statement: "Claim and token format policy"
    category: authorization
    applies_to: "Claim and token format policy"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Use the intersection of authorized scopes, registered client limits, grant and resource policy. Keep tenant and audience bound in all formats. Apply configured signed JWT, JWE or opaque policy, and require appropriate proof and validation."
    violation_behavior: "Reject disallowed claims, audience, format or tenant context."
    source: [FR13, FR19, FR20, FR25]
  - id: BR3.2
    statement: "Opaque status and grant revocation"
    category: constraint
    applies_to: "Opaque status and grant revocation"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Introspection must consult durable current token, grant and session state for the authorized API. A revoked or expired opaque token is inactive. Previously issued offline JWTs retain their approved lifetime."
    violation_behavior: "Deny unauthorized introspection and fail closed when current state is unavailable."
    source: [FR20, FR23, FR24]
  - id: BR3.3
    statement: "Refresh family rotation"
    category: constraint
    applies_to: "Refresh family rotation"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Rotate atomically with one current generation. Default access and ID lifetimes to 10 minutes. Limit refresh to 14 days sliding and 90 days absolute. Use a 10-second grace window for a duplicate against the same authorization. Reject a duplicate inside grace without issuing another successor or revoking the active family. Reuse outside grace ends the family per policy."
    violation_behavior: "Reject lost or invalid generations. A caller that cannot recover the committed successor must reauthenticate."
    source: [FR21, FR24]
  - id: BR4.1
    statement: "User-bound authorization storage"
    category: constraint
    applies_to: "User-bound authorization storage"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Write U3 user-bound grants and tokens through the shared tenant-and-subject C09 contract so U2 privacy operations can find and erase eligible records."
    violation_behavior: "Refuse inconsistent tenant or subject bindings and avoid partial success."
    source: [FR14, NFR6]
  - id: BR4.2
    statement: "Key publication and overlap"
    category: policy
    applies_to: "Key publication and overlap"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Publish a new public key before issuing with it. Retain prior public material through the longest outstanding token lifetime and approved clock tolerance."
    violation_behavior: "Stop affected issuance if signing readiness cannot be established."
    source: [NFR4]
  - id: BR4.3
    statement: "Protocol audit"
    category: policy
    applies_to: "Protocol audit"
    trigger: Evaluate at the owning workflow before any issuance or protected change.
    logic: "Send U3 client, secret-rotation and revocation outcomes using C10 with stable event IDs, opaque identifiers and approved fields. Keep credentials, tokens and sensitive request data out."
    violation_behavior: "Surface failures through the established audit boundary."
    source: [FR27, NFR5]
```

| Rule | Decision |
| --- | --- |
| BR1.1 | Tenant registration and public code flow |
| BR1.2 | Service principal |
| BR1.3 | Device approval and polling |
| BR2.1 | Policy-gated protocol options |
| BR2.2 | Separate general exchange |
| BR2.3 | DPoP and token binding |
| BR2.4 | Credential overlap |
| BR3.1 | Claim and token format policy |
| BR3.2 | Opaque status and grant revocation |
| BR3.3 | Refresh family rotation |
| BR4.1 | User-bound authorization storage |
| BR4.2 | Key publication and overlap |
| BR4.3 | Protocol audit |
