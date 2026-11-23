# Browser Sign-in Logical Components

| Boundary | Runtime part | Isolation and failure behavior |
|---|---|---|
| Public issuer and product UI | One Identity Server process per replica | Fixed issuer origin and same-origin UI interactions. Apply tenant and CSRF checks before state changes. |
| Tenant directory and client policies | Tenant, Identity, ClientRegistry and AdminPermissions modules | Keep routes and data ownership tenant-qualified. Reject authentication or writes when required data is unavailable. |
| Authorization and verification | Authorization module and sample resource API | Persist single-use code, session and grant associations. The sample API verifies against expected tenant, issuer and audience. |
| Shared dependencies | SQL Server routes, Redis, protected key material | Configure per deployment with bounded connections. Keep unrelated tenant and environment access denied. |
| Telemetry | In-process producers and external collector | Keep sanitized events separate from restricted access logs. Make delivery failures visible without exposing log data from the product. |
| Sample fixtures and schema job | Verification-only clients and a separately executable job | Keep the sample clients outside the deployable Identity Server. Use production-like data structure with disposable fixtures. |

**NFR7.1.** Structure the host and adapters for rule-level tests and end-to-end fixture tests. Build an executable browser-to-API check that verifies valid sign-in, verifier rejection and wrong-tenant denial.

**NFR8.1.** Use the approved UI design system and keep label association, error focus and keyboard navigation in the browser workflow design. Run accessibility checks on rendered UI, including narrow layouts.

**NFR10.1.** Capture onboarding time and valid sign-in success from repeatable journeys. U6 verifies launch measures, conformance, and vulnerability age with evidence tied to a release candidate.

## Sources

- [Performance requirements](../nfr-requirements/performance-requirements.md)
- [Security requirements](../nfr-requirements/security-requirements.md)
- [Scalability requirements](../nfr-requirements/scalability-requirements.md)
- [Reliability requirements](../nfr-requirements/reliability-requirements.md)
- [Observability requirements](../nfr-requirements/observability-requirements.md)
- [Stack and test decisions](../nfr-requirements/tech-stack-decisions.md)
- [Functional specification](../functional-design/functional-spec.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
