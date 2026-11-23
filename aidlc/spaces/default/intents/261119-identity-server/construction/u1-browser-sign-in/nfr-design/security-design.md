# Browser Sign-in Security Design

- **NFR1.1.** Terminate HTTPS at the approved ingress and trust forwarded request details only from configured proxies. Keep the issuer origin fixed. Protect the issuer cookie with Secure, HttpOnly and a SameSite policy compatible with the approved flow. Apply login and token throttles using tenant-bound identity where known. Bound unidentified traffic separately. Return neutral authentication errors and serve sensitive responses without caching.
- **NFR1.2.** Credential, tenant-change, consent and registration writes use same-origin browser endpoints and server-validated CSRF protection in addition to OAuth state. Bind the authorization request to the authenticated tenant, opaque user subject, and server-side session ID before creating a short-lived code. The server-to-server token request uses the persisted context and checks its session association. It carries no browser session cookie. Verify the registered client, exact callback, S256 verifier, and current grant and session state before atomically marking the code consumed.
- **NFR1.3.** Resolve an explicit tenant consent setting from Tenant policy. Only a first-party client authorized by that setting receives the test exemption. A client-supplied or registration first-party flag alone cannot skip consent. Keep secret verifiers, issuer signing keys and shared cookie key material scoped to the environment and protected at rest. Publish only public signing material.
- **NFR6.1.** Treat the verified tenant and subject as a pair for all privacy reads and erasure. A tenant-scoped Authorization store uses minimal projections and a stable request ID for resumable operations. Erasure follows the approved retention policy and produces no raw tokens or secrets in results or diagnostics.
- **NFR6.2.** Tenant owns routing and region restrictions. Resolve the data route from verified tenant state before accessing tenant data. Validate object ownership again at data access and include the tenant in shared-store indexes and key namespaces.

Verify rejection of missing CSRF context, invalid credential or membership, code replay, wrong tenant, wrong audience and disallowed consent exemption. The authorized test client registration is a same-origin product interaction with the same write authorization and CSRF checks as sign-in. Keep CSP, escaping, and form labels consistent with the application design system.

## Sources

- [Performance requirements](../nfr-requirements/performance-requirements.md)
- [Security requirements](../nfr-requirements/security-requirements.md)
- [Scalability requirements](../nfr-requirements/scalability-requirements.md)
- [Reliability requirements](../nfr-requirements/reliability-requirements.md)
- [Observability requirements](../nfr-requirements/observability-requirements.md)
- [Stack and test decisions](../nfr-requirements/tech-stack-decisions.md)
- [Functional specification](../functional-design/functional-spec.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
