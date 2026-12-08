# U3 Functional Design — OAuth and Token Policies

U3 owns US4.1–US4.6 and its assigned portions of US3.4, US3.5, US5.5 and US6.2. The shared issuer, authorization grant and tenant binding carry forward from U1 and U2. DPoP is opt-in for launch, and mutual TLS is deferred.

## Entity relationships

```mermaid
erDiagram
    CLIENT_REGISTRATION ||--o{ CLIENT_CREDENTIAL : owns
    CLIENT_REGISTRATION ||--o{ PROTOCOL_TRANSACTION : starts
    CLIENT_REGISTRATION ||--o{ GRANT : receives
    CLIENT_REGISTRATION ||--o{ TOKEN_RECORD : receives
    GRANT |o..o{ TOKEN_RECORD : authorizes
    GRANT ||--o{ REFRESH_FAMILY : binds
    API_RESOURCE_POLICY ||--o{ TOKEN_RECORD : constrains
```

Text fallback. A tenant registration owns credentials and protocol transactions and receives grants and tokens. A user grant can own tokens and refresh families. Service tokens carry their client identity without a user grant. Every token is constrained by its resource policy in the resolved tenant.

## Workflows

1. **SPA and mobile.** Accept an enabled public registration and bind the exact callback, granted scopes and PKCE challenge to the tenant transaction. Complete sign-in and consent through the approved issuer. Redeem once, and carry the validated proof binding through issuance and refresh when DPoP is enabled. Keep existing confidential web sign-in compatible.
2. **Client credentials.** Verify the authorized confidential registration and credential, intersect scopes and audience, and issue a token for the service principal. Downstream APIs distinguish service permissions from user permissions using their approved authorization policy.
3. **Device authorization.** The requesting client obtains a time-limited transaction. The user verifies and chooses whether to approve on the issuer using a second device. Honor polling limits, maintain a single durable approval state, and allow one successful exchange before expiry. Denial, expiration or a different client cannot issue a token.
4. **Discovery and higher assurance.** Publish supported capabilities and public signing keys. UserInfo requires the approved user access and scopes. Apply the configured client policy independently for signed assertions, PAR, token exchange and DPoP. Protect managed credentials with the authorized rotation and recovery path. Keep employee support exchange on its separately authorized path. Honor the outbound trust controls from C06 for remote verification material.
5. **Token issuance and validation.** Bind tenant, resource audience, authorized scope and subject kind before choosing format. Support signed JWT, policy-selected JWE, and revocable opaque tokens. Offline JWT validation enforces tenant, issuer and audience. Authorized opaque introspection observes revocation immediately using authoritative state. Invalidate refresh access when the associated grant or session ends.
6. **Refresh.** Conditionally advance one refresh generation in durable storage. A concurrent request for the prior generation inside the 10-second grace window receives a denial without issuing another successor or ending the family. Outside grace, revoke the family per the approved replay policy. Do not extend the absolute expiry. If a response was lost and the client never received the successor, the client reauthenticates. Verify that failure, race and retry paths never produce two successors.
7. **Privacy, audit and signing.** Write new user-bound OAuth records to the existing C09 boundary under exact tenant and subject. Submit the U3 portion of official audit events through C10. Publish new verification keys before activating them and keep prior keys published through the last applicable token expiry and tolerance. U5 owns collector delivery and U6 owns assembled release verification.

## State transitions

| Record | Transitions |
| --- | --- |
| Device transaction | Pending → approved or denied. Approved → consumed. Pending or approved → expired. |
| Pushed request | Pending → consumed or expired. |
| Refresh family | Active → advanced by one generation after each successful rotation. Active → revoked or expired. |
| Opaque token | Active → inactive on token expiry or revocation, or revocation of its linked session or grant. |
| Credential | Staged → active → overlap → retired, with immediate revocation when authorized. |
| Signing key | Staged → published → signing → verification only → retired. |

Verify the flows with registered reference clients, two isolated tenants, both user and service subjects, policy mismatch, expired state, grant and session revocation, and concurrent refresh requests. Exercise negative outcomes with controlled fixtures. Verify that credential rotation and token outcomes keep secrets out of C10 audit. Verify U3's persisted user-bound records using C09 directly. Preserve published endpoint and key behavior in coordinated rollout.

## Rules summary

Client flows use BR1.1–BR1.3. Protocol features and credentials use BR2.1–BR2.4. Token and revocation behavior uses BR3.1–BR3.3. Privacy, key lifecycle and audit use BR4.1–BR4.3.

## Sources

- [Assigned stories](../../../inception/user-stories/stories.md), [unit map](../../../inception/units-generation/unit-of-work-story-map.md) and [approved requirements](../../../inception/requirements-analysis/requirements.md)
- [Approved contracts](../../../inception/contract-design/contract-summary.md), [component catalogue](../../../inception/domain-design/components.md) and [DPoP release decision](functional-design-questions.md)
