# Browser Sign-in Performance Design

- **NFR2.1.** Token redemption uses an indexed read by protected code reference, current registration lookup by tenant and client, and one transactional redemption. Pool connections by resolved route with finite limits. Cache issuer discovery and public keys with bounded freshness. Keep secrets and token issuance state out of caches accessible to callers.
- **NFR2.2.** Keep tenant resolution and client lookup indexed and tenant-qualified. Reuse the authoritative tenant candidate only inside the current browser request. Serve versioned UI assets with cacheable content names and serve the sensitive interaction result with controls appropriate to authentication data.
- Record end-to-end p95 below 150 ms for token redemption and below 500 ms for Identity Server work in interactive sign-in under the approved peak workload. Analyze database, credential verification, signing and host overhead separately using traces. An optimization must preserve tenant checks and revocation semantics. Low-level budgets are guided by baseline measurements from the target test environment.

## Sources

- [Performance requirements](../nfr-requirements/performance-requirements.md)
- [Security requirements](../nfr-requirements/security-requirements.md)
- [Scalability requirements](../nfr-requirements/scalability-requirements.md)
- [Reliability requirements](../nfr-requirements/reliability-requirements.md)
- [Observability requirements](../nfr-requirements/observability-requirements.md)
- [Stack and test decisions](../nfr-requirements/tech-stack-decisions.md)
- [Functional specification](../functional-design/functional-spec.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
