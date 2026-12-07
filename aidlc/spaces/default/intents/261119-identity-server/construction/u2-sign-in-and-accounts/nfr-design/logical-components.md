# U2 Logical Components

Requirements covered — NFR7.1, NFR8.1, NFR9.1.

| Component | Responsibility | Failure boundary |
| --- | --- | --- |
| Shared issuer and Angular experience | Bound authentication, invite, consent and self-service UI | Retention configuration errors leave ordinary sign-in available. |
| Identity and tenant routing | Member accounts, approved providers, invites, credential version and durable recovery records | Missing tenant or credential state denies the affected operation. |
| Authorization | Tenant Grant, sessions, linked refresh families and C09 data | Checks grant, session and version before protected authorization. |
| Federation and messaging adapters | C06 binding, approved destinations and protected secret references | Bound network work and scope failures to the affected integration. |
| Privacy orchestration | Verified request, policy revision, protected artifacts and cleanup state | Resume by request and step, with explicit authorized reconciliation for invalid policy. |
| Audit and telemetry | Stable C10 submissions, safe diagnosis and alerting | Preserve existing telemetry and surface retries through approved paths. |

Keep the existing pinned shared image and a separate migration job. Verify ordered migrations with U1 data before release. Use fixture OIDC and messaging, layer-by-layer tests, browser accessibility checks against the approved criteria, and U1 regression evidence. Hand over conformance, scale and production environment verification to their existing release owners.

## Sources

- [U2 requirements](../nfr-requirements/security-requirements.md), [retention decision](../nfr-requirements/nfr-requirements-questions.md), and [requirements review](../nfr-requirements/reviews/review-01.md)
- [Functional design review](../functional-design/reviews/review-01.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)
