# Browser Sign-in Reliability Design

- **NFR3.3.** ServiceOperations owns the monthly availability signal. Use scheduled valid sign-in and protected-resource synthetic probes from the monitoring boundary. Availability is successful scheduled probes divided by scheduled opportunities over the calendar month. A timeout or unavailable dependency causing flow failure counts against the objective. Record probe exclusions explicitly. Track real request outcomes separately. Verify five-minute RPO and one-hour RTO with timestamped restore exercises in U6.
- **NFR4.1.** Use deployment-scoped shared Data Protection keys and Redis session state. Any healthy replica can read the current session without local affinity. Reject unverified sessions when the state store or key ring is unavailable. Use the current replica to surface a controlled error and verify continuity when an app replica fails.
- **NFR4.2.** Publish the active public key through discovery and support overlapping public keys. Create and publish the replacement before signing with it. Retain the retiring public key through last-token expiry. The later rotation implementation and release verification use the same publication rules.
- **NFR9.1.** Use one build output with environment configuration and external secret references. Schema upgrade, backup and recovery belong to the separate migration job. Qualify shared state and storage routes per environment before start.

Retry only eligible transient reads or contract-defined replay-safe operations. Use one bounded policy per outbound call with backoff, jitter and a breaker. Credential entry, code redemption and one-time issuance follow their own ambiguity handling and are not blindly replayed. Liveness describes host health. Readiness gates traffic when required runtime state is unavailable.

## Sources

- [Performance requirements](../nfr-requirements/performance-requirements.md)
- [Security requirements](../nfr-requirements/security-requirements.md)
- [Scalability requirements](../nfr-requirements/scalability-requirements.md)
- [Reliability requirements](../nfr-requirements/reliability-requirements.md)
- [Observability requirements](../nfr-requirements/observability-requirements.md)
- [Stack and test decisions](../nfr-requirements/tech-stack-decisions.md)
- [Functional specification](../functional-design/functional-spec.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
