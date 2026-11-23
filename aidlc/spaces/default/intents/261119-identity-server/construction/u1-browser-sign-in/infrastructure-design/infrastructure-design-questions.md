# Browser Sign-in Infrastructure Decisions

## Q1. What infrastructure should U1 plan before the production target is chosen?

A. Use a portable application image with isolated SQL Server, Redis, signing/key material and telemetry fixtures. Preserve a separate schema job and defer production provider, region and rollout selection.
B. Choose and provision a production provider now.
X. Other (please specify)

[Answer]: A. The approved delivery plan requires self-hosted and cloud portability and holds deployment pending release promotion. The first unit verifies the browser path with isolated dependencies.

## Sources

- [Performance design](../nfr-design/performance-design.md)
- [Security design](../nfr-design/security-design.md)
- [Scalability design](../nfr-design/scalability-design.md)
- [Reliability design](../nfr-design/reliability-design.md)
- [Observability design](../nfr-design/observability-design.md)
- [Logical components](../nfr-design/logical-components.md)
- [Functional specification](../functional-design/functional-spec.md)
- [Domain components](../../../inception/domain-design/components.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
