# Identity Server Delivery Plan

A Bolt is one build pass over an approved unit, ending with a running result and a verification checkpoint. Build serially, one unit per Bolt. Use short-lived branches and squash-merge to the `main` integration branch. Build each testable layer before writing and running its tests.

## Release scope and deployment

Target the approved Must Have stories and launch checks for v1. Public self-registration, early revocation of delegated support tokens, and detailed OTLP receiver deduplication and per-event recovery remain deferred. Keep v1 failure reporting for audit delivery and verify the agreed recovery behavior. Keep deployment on hold pending release promotion approval.

Build and verify one ASP.NET Core Identity Server application for self-hosted and cloud environments, with a separate schema migration executable. The approved runtime target is .NET 11, subject to stable dependency and runtime image compatibility checks before pinning. All Identity Server UI controls use PrimeNG v21 components or directives in Angular. The sample web app and sample API remain verification fixtures. [Design system](../refined-mockups/design-system-mapping.md#frontend-implementation)

## Before application coding

Notify the user when the first Code Generation plan is ready. Pause at that approval gate before applying any application code changes. The greenfield repository has no runnable project verification command yet. Propose the actual command at the first applicable verification checkpoint, including the required unit, integration and integrated browser tests. Obtain approval before recording or executing it as the checkpoint command.

## Bolt 1 · Browser sign-in

- **Unit.** U1, `u1-browser-sign-in`.
- **Done when.** A test tenant and seeded user are available, an authorized admin can register the confidential test client, and a real browser completes Authorization Code with S256 PKCE. The sample API validates the token and expected tenant. The shared Authorization data contract, audit submission interface, shared keys and Redis session configuration have their initial checks. The first-slice Identity Server screens use Angular and PrimeNG v21.
- **Hypothesis.** Registration, tenant resolution, sign-in, issuance, and API validation work together on the same issuer.
- **Demo.** Register the test client, sign in through the browser, call the sample API in the expected tenant, and show the same token denied for a mismatched tenant. Demonstrate the denial outcome for invalid PKCE.

## Bolt 2 · Sign-in and account management

- **Unit.** U2, `u2-sign-in-and-accounts`.
- **Done when.** Tenant authentication policy, recovery and MFA, passkeys, federation, invite activation, account changes, consent, session control, and personal-data request behavior pass their assigned checks. The request workflow uses the scoped Authorization store contract. Verify Angular and PrimeNG v21 screens against the approved accessibility criteria.
- **Hypothesis.** Tenant-specific sign-in and account rules can be tested against the shared interfaces with replaceable identity and messaging providers.
- **Demo.** Activate an invitation, complete stronger sign-in, and revoke only the selected session. Exercise a verified personal-data request against seeded records.

## Bolt 3 · OAuth clients and token policies

- **Unit.** U3, `u3-oauth-and-token-policies`.
- **Done when.** Assigned SPA, mobile, service, and device flows, discovery, opt-in protocol features, token format and refresh policies, and signing-key overlap pass the approved checks. Client key fetching enforces the outbound destination policy. Verify that user-bound grant and token records remain covered by the shared data contract.
- **Hypothesis.** Reference clients can use their permitted profiles without weakening tenant isolation or changing the working browser flow.
- **Demo.** Exercise reference clients, show a disabled grant denied, and demonstrate opaque-token status and signed-token validation under their configured policies.

## Bolt 4 · Tenant and employee administration

- **Unit.** U4, `u4-tenant-and-employee-admin`.
- **Done when.** Provisioning and resumption, tenant storage-tier moves, resource management, read-only support, employee roles, and delegated access pass their assigned authorization and audit checks. Verify tenant-relative `/api/v1` resource lookups, validation of separate sign-in and post-logout URIs, stale-version rejection, idempotent writes, and one-time credential recovery. Use PrimeNG v21 in both Angular administration portals.
- **Hypothesis.** The same application can enforce tenant admin and employee support boundaries through their respective entry points.
- **Demo.** Provision a tenant, manage a client registration as its tenant admin, reject wrong-tenant access, and complete a tenant-scoped employee support action with separate local and audit attribution.

## Bolt 5 · Migration and observability

- **Unit.** U5, `u5-migration-and-observability`.
- **Done when.** The separate database migration executable and in-host pruning and telemetry handle catalog, pooled, and dedicated targets. Verify backup and recovery, expiry-based pruning, redaction, access restrictions, and correlation. Surface OTLP partial rejections and delivery failures. Verify log viewing, search, and export through the observability platform.
- **Hypothesis.** Schema and telemetry operations can be verified against disposable databases and a collector without a production rollout.
- **Demo.** Rehearse a migration and recovery, prune expired records, and show sanitized, correlated signals in the test observability setup.

## Bolt 6 · Packaging and release verification

- **Unit.** U6, `u6-packaging-and-release-verification`.
- **Done when.** Build verifiable application and migration artifacts. Run checks for image portability, CI analysis and scanning, conformance, performance, key rotation, replica failover, privacy and tenant isolation, and migration recovery. Record launch evidence and any gaps relative to approved targets. Production deployment requires release promotion approval.
- **Hypothesis.** The assembled application and migration job meet the v1 launch criteria on the same versioned artifacts.
- **Demo.** Show a signed-in session surviving a replica loss, a privacy request covering records from the enabled flows, and a release rehearsal tied to artifact digests.

## Sources

- [Delivery decisions](delivery-planning-questions.md)
- [Approved requirements](../requirements-analysis/requirements.md)
- [Unit definitions](../units-generation/unit-of-work.md)
- [Unit dependencies](../units-generation/unit-of-work-dependency.md)
- [Story assignments](../units-generation/unit-of-work-story-map.md)
- [Approved contracts](../contract-design/contract-summary.md)
- [Team practices](../practices-discovery/team-practices.md)
