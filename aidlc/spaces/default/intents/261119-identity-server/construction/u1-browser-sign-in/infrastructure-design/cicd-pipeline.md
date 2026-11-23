# Browser Sign-in Build and Release Pipeline Design

This is a pipeline design for later implementation. The deployment promotion workflow remains on hold.

| Step | Check and result |
|---|---|
| Restore | Use the approved .NET 11 SDK, a compatible Node environment, and pinned stable dependency versions. Restore backend packages and the Angular and PrimeNG v21 frontend using lock files. |
| Build | Run backend analyzers and produce Angular assets served by the single Identity Server application. Build the confidential sample web app and API as separate fixtures. |
| Verify | Run layer tests after the corresponding implementation, then integration tests against isolated SQL Server and Redis. Run real browser registration/sign-in with correct and wrong-tenant API requests and verify invalid PKCE, form protection, and approved UI controls. |
| Scan | Run dependency and container scans and retain reports. Capture browser accessibility and protocol verification evidence. Full OpenID conformance and independent assessment are release checks. |
| Package | Bind the application image and separate migration artifact to the same source revision and artifact digests. Keep credentials outside build arguments and logs. |
| Rehearse | Check dependency readiness, rehearsal migration and rollback, and controlled replica removal in a test environment. Keep reversible image and schema compatibility evidence. |
| Promote | Use a separately approved release promotion procedure. A future rollout strategy must preserve schema compatibility and shared session state during replacement. |

A real verification command will be proposed once the build exists. Test reports identify environmental blockers and which checks actually ran.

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
