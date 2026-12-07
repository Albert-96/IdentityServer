# U2 Performance Design

Requirements covered — NFR2.1, NFR2.2.

Measure active issuer time per sign-in transaction from its first accepted issuer request through the final authorization response, denial or terminal fault. Sum server processing, local dependency waits and in-process queueing across requests, counting overlapping intervals once. Exclude user wait between requests and exclude time awaiting the external provider. Publish exactly one duration sample for a terminal transaction. Report abandonment separately. Break out local, federated, and MFA results and keep step spans for diagnosis. Validate <500 ms p95 under the expected peak and <150 ms p95 at the token endpoint during concurrent account operations.

Start benchmarking with internal budgets of 250 ms for credential and factor work, 150 ms for tenant and authorization data access and 100 ms for dispatch and UI response. Tune with measured queue and database times. Use tenant-keyed indexes and continuation cursors. Reuse current SQL and Redis connection pools. Cache validated provider metadata for a bounded interval keyed by tenant and configuration revision, while reading authoritative account, credential and revocation state for protected decisions. Bound expensive password verification and isolate provider calls and background jobs from the interactive path.

## Sources

- [U2 requirements](../nfr-requirements/security-requirements.md), [retention decision](../nfr-requirements/nfr-requirements-questions.md), and [requirements review](../nfr-requirements/reviews/review-01.md)
- [Functional design review](../functional-design/reviews/review-01.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)
