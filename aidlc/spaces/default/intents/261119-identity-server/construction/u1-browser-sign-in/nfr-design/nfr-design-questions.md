# Browser Sign-in Quality Design Decisions

## Q1. What patterns should U1 follow for protection and failure handling?

A. Use the approved single application with tenant-qualified storage, shared session infrastructure, bounded retry at eligible boundaries, and external OpenTelemetry collection.
B. Introduce network service boundaries for each logical component.
X. Other (please specify)

[Answer]: A. The approved unit topology and C01 through C15 already specify the transport and trust boundaries. U1 uses local fixtures to validate them. Production infrastructure choices are handled in Infrastructure Design.

## Sources

- [Performance requirements](../nfr-requirements/performance-requirements.md)
- [Security requirements](../nfr-requirements/security-requirements.md)
- [Scalability requirements](../nfr-requirements/scalability-requirements.md)
- [Reliability requirements](../nfr-requirements/reliability-requirements.md)
- [Observability requirements](../nfr-requirements/observability-requirements.md)
- [Stack and test decisions](../nfr-requirements/tech-stack-decisions.md)
- [Functional specification](../functional-design/functional-spec.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
