# Browser Sign-in Scalability Design

- **NFR3.1.** Use independently sized application replicas with indexed tenant and client lookups. Start on pooled tenant data and support routing to approved dedicated databases through an opaque route. Run representative load before sizing connection limits or setting scale thresholds. Track p95, dependency saturation, concurrent requests and failed requests at the approved initial and growth workloads.
- **NFR3.2.** Route each incoming request to any healthy instance. Store auth session state and protected keys outside the instance and bind caches and database requests to tenant identity. Scale the application when sustained saturation or target breaches are reproducible under load. Keep the minimum planned production topology of two replicas in separate zones where supported.

## Sources

- [Performance requirements](../nfr-requirements/performance-requirements.md)
- [Security requirements](../nfr-requirements/security-requirements.md)
- [Scalability requirements](../nfr-requirements/scalability-requirements.md)
- [Reliability requirements](../nfr-requirements/reliability-requirements.md)
- [Observability requirements](../nfr-requirements/observability-requirements.md)
- [Stack and test decisions](../nfr-requirements/tech-stack-decisions.md)
- [Functional specification](../functional-design/functional-spec.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
