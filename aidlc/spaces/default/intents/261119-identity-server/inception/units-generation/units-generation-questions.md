# Units Generation Questions

The [approved Domain Design](../domain-design/components.md) gives each component its own responsibilities. The [approved requirements](../requirements-analysis/requirements.md) call for a shared issuer, one application image across environments, and a separate database migration job. The [approved stories](../user-stories/stories.md) define the first browser sign-in slice through the sample API's tenant check.

## Q1. How should the Identity Server be deployed initially?

A. Deploy one ASP.NET Core application for the issuer, account UI, administration portal, and management API. Keep internal component boundaries and run database migrations as a separate job. Keep the test web app and sample API outside the production Identity Server deployment (Suggested).
B. Deploy the administration surfaces independently of the issuer and account UI. Keep one issuer and the separate migration job, and define the network contracts needed between deployments.
X. Other (please specify)

[Answer]: A. Use one ASP.NET Core application on the latest stable .NET release for both self-hosted and cloud deployments. Keep database migrations in a separate job and the sample web app and API outside the production deployment.

**Recorded:** 2026-11-21T12:06:53Z. **Mode:** chat. **Source:** message 74c59ff6.

## Q2. How should we group the implementation work?

A. Group it by user-facing capability. Keep the first browser sign-in flow together from test client registration through the sample API's tenant check. Group the remaining account and protocol features, administration, and operational work by capability. Record the dependencies that each unit's code or tests require (Suggested).
B. Group it primarily by technical component, with separate units for areas such as tenant routing, identity, protocol issuance, and UI. Map the browser sign-in flow across those units and verify it once its dependencies are available.
X. Other (please specify)

[Answer]: A. Group work by user-facing capability. Keep the browser sign-in slice end to end and make each unit independently testable as far as its real dependencies allow.

**Recorded:** 2026-11-21T12:06:53Z. **Mode:** chat. **Source:** message 74c59ff6.

## Proposed decomposition plan

Ship one ASP.NET Core Identity Server application for self-hosted and cloud environments. Use the same application image across environments and configure it at deployment. The separate migration job handles database schema upgrades. The sample web app and API are test fixtures outside the production Identity Server deployment.

The latest stable release at this decision is .NET 11.0. This decision supersedes the .NET 10 target in the earlier requirements baseline. Verify stable SDK, runtime image, OpenIddict, and EF Core compatibility when selecting and pinning implementation versions. [Microsoft .NET release list](https://dotnet.microsoft.com/en-us/download/dotnet)

| Proposed unit | Kind | Scope and independent verification | Direct dependencies |
|---|---|---|---|
| U1 · Browser sign-in | service | Establish the Identity Server host and prove test client registration, local browser sign-in with PKCE, and sample API acceptance and wrong-tenant denial. Use a configured tenant, seeded user, and disposable test environment. | None |
| U2 · Sign-in and account management | service | Extend sign-in, MFA, passkeys, federation, invitations, account recovery, consent, sessions, and privacy workflows. Exercise each flow with tenant fixtures and provider test doubles where applicable. | U1 |
| U3 · OAuth clients and token policies | service | Add public, service, and device client flows, discovery and higher-assurance options beyond the first slice, and token and resource policies. Exercise flows with reference clients and API fixtures. | U1 |
| U4 · Tenant and employee administration | service | Add portal and management API operations, tenant provisioning and storage-tier moves, the merged tenant admin role, employee administration, and delegated support. Verify role, scope, tenant, and data isolation with separate tenant fixtures. | U1, U2, U3 |
| U5 · Migration and observability | service | Deliver the schema migration executable, scheduled pruning, and full telemetry integration. Exercise migration and recovery against disposable databases and verify log routing, redaction, and correlation through a test collector. | U1, U2, U3, U4 |
| U6 · Packaging and release verification | packaging | Package the application and migration job and verify image portability, CI checks, conformance, performance, failover, and key rotation in a release test environment. | U1, U2, U3, U4, U5 |

U1 through U4 and the in-host parts of U5 contribute to the same application. Cross-unit runtime calls use internal component interfaces. U2 and U3 can be developed and tested in parallel once U1 provides the shared interfaces. Each unit has its own test entry point, runs with its declared dependencies, and uses controlled fixtures or test doubles at external boundaries. U6 verifies behavior that requires the assembled system.

## Review refinements

U1 owns the shared Authorization data contract and cross-replica session configuration. U2 uses the data contract for verified privacy requests, and U3 verifies that the OAuth records it creates are covered. U6 verifies privacy coverage and session failover in the assembled system. U2 through U4 are in-host extensions of the single Identity Server executable. See [Unit definitions](unit-of-work.md) for the detailed ownership boundaries.
