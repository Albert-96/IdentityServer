# User Story to Unit Map

Every approved story has an implementing unit. For shared stories, each named unit owns the portion described in the last column. The first unit listed is the primary traceability target. Self-registration remains assigned to the account unit for a release after the initial invite-only release.

| Story | Unit ID | Directory | Ownership |
|---|---|---|---|
| US1.1 | U1 | u1-browser-sign-in | Tenant-bound confidential test client registration. |
| US1.2 | U1 | u1-browser-sign-in | Local browser sign-in and PKCE through the shared issuer. |
| US1.3 | U1 | u1-browser-sign-in | Offline signature and expected-tenant checks in the sample API. |
| US2.1 | U1 | u1-browser-sign-in | Tenant discovery, neutral prompts, and membership denial. |
| US2.2 | U1; U2 | u1-browser-sign-in; u2-sign-in-and-accounts | Tenant credential checks in U1 and tenant password policy and lockout in U2. |
| US2.3 | U2 | u2-sign-in-and-accounts | MFA, recovery codes, passkeys, step-up, and fresh sign-in. |
| US2.4 | U2; U4 | u2-sign-in-and-accounts; u4-tenant-and-employee-admin | Federation and account provisioning in U2, provider management in U4. |
| US2.5 | U1; U2 | u1-browser-sign-in; u2-sign-in-and-accounts | Accessible first-slice sign-in in U1 and account UI and replaceable messaging in U2. |
| US3.1 | U2 | u2-sign-in-and-accounts | Invitation activation and expiry handling. |
| US3.2 | U2 | u2-sign-in-and-accounts | Deferred opt-in self-registration capability. |
| US3.3 | U2 | u2-sign-in-and-accounts | Account management and recovery. |
| US3.4 | U2; U3 | u2-sign-in-and-accounts; u3-oauth-and-token-policies | Consent, session lifecycle, and grant and refresh revocation in U2. Opaque-token status after revocation in U3. |
| US3.5 | U2; U1; U3; U6 | u2-sign-in-and-accounts; u1-browser-sign-in; u3-oauth-and-token-policies; u6-packaging-and-release-verification | U2 implements the verified request workflow. U1 provides scoped export and erasure operations on the Authorization store. U3 stores user-bound OAuth records under that contract and verifies their coverage. U6 implements the integrated privacy verification across enabled flows. |
| US4.1 | U3 | u3-oauth-and-token-policies | Public SPA integration. |
| US4.2 | U3 | u3-oauth-and-token-policies | Public mobile client integration. |
| US4.3 | U3 | u3-oauth-and-token-policies | Service client credentials. |
| US4.4 | U3 | u3-oauth-and-token-policies | Device authorization flow. |
| US4.5 | U3 | u3-oauth-and-token-policies | Discovery and higher-assurance options, secret rotation, and protocol checks. |
| US4.6 | U3 | u3-oauth-and-token-policies | Token policy, claims, JWT and opaque validation, and refresh rotation. |
| US5.1 | U4 | u4-tenant-and-employee-admin | Tenant lifecycle, isolation, and storage-tier moves. |
| US5.2 | U4 | u4-tenant-and-employee-admin | Tenant user and resource operations through the portal and management API. |
| US5.3 | U4 | u4-tenant-and-employee-admin | Tenant-scoped client registration management and field validation. |
| US5.4 | U4 | u4-tenant-and-employee-admin | Authorized record views and mutation denial for read-only support. |
| US5.5 | U5; U1; U2; U3; U4 | u5-migration-and-observability; u1-browser-sign-in; u2-sign-in-and-accounts; u3-oauth-and-token-policies; u4-tenant-and-employee-admin | U1 through U4 submit sanitized events for their own operations. U5 covers delivery, recovery, and external log access and protection. |
| US5.6 | U4 | u4-tenant-and-employee-admin | Root bootstrap and platform and tenant admin delegation. |
| US5.7 | U4 | u4-tenant-and-employee-admin | Employee-only support exchange, scoped operations, and attributable audit events. |
| US6.1 | U5 | u5-migration-and-observability | Scheduled pruning across active tenant databases. |
| US6.2 | U6; U1; U3 | u6-packaging-and-release-verification; u1-browser-sign-in; u3-oauth-and-token-policies | U1 implements shared Data Protection keys and Redis session continuity. U3 implements signing-key overlap and publication. U6 owns integrated peak-load, replica failover, and signing-key rotation tests. |
| US6.3 | U5; U6 | u5-migration-and-observability; u6-packaging-and-release-verification | Migration and telemetry behavior in U5, packaged rehearsal and release evidence in U6. |
| US6.4 | U6 | u6-packaging-and-release-verification | CI evidence, conformance and independent checks, and readiness measurements. |

## Work within each unit

- **U1.** Establish tenant routing and client registration, build the browser flow, and verify it against the sample API.
- **U2.** Extend identity policies and account operations, then connect the sign-in and self-service flows and verify them with their external adapters.
- **U3.** Establish client and resource policies, add protocol flows and validation, and verify with reference clients.
- **U4.** Establish operation authorization, connect portal and API workflows to the owning components, and verify tenant isolation, safe retry, and delegated support.
- **U5.** Wire the schema migration executable and operational jobs, then verify telemetry handling and recovery against disposable databases and a test collector.
- **U6.** Package the application and migration job, then run the integrated release verification suites.

## Sources

- [Approved user stories](../user-stories/stories.md)
- [Unit definitions](unit-of-work.md)
- [Unit dependencies](unit-of-work-dependency.md)
