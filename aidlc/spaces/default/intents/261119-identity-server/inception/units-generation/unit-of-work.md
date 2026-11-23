# Identity Server Units of Work

## Deployment model

One ASP.NET Core Identity Server executable hosts the issuer, account UI, employee and tenant portals, and management API. Ship the same application image to self-hosted and cloud environments with environment configuration and secrets supplied at deployment. Run schema upgrades in a separate migration job. The sample web app and API are verification fixtures outside the production deployment.

U1 establishes the Identity Server executable. U2, U3, and U4 extend that executable with independently testable capabilities. Their `service` kind describes the runtime they extend. Their code is built and deployed with U1 in the same application image. U5 supplies the separate migration executable and adds operational capabilities to the Identity Server.

The approved target is the latest stable .NET release, .NET 11.0 when this plan was approved. It supersedes the .NET 10 baseline. Pin a stable SDK and runtime after verifying compatibility with OpenIddict, EF Core, SQL Server, and the production image. [Platform decision](units-generation-questions.md#q1-how-should-the-identity-server-be-deployed-initially)

| Unit ID | Directory | Unit | Kind | Deployment | Complexity |
|---|---|---|---|---|---|
| U1 | u1-browser-sign-in | Browser sign-in | service | Identity Server executable and non-production fixtures | L |
| U2 | u2-sign-in-and-accounts | Sign-in and account management | service | In-host extension of the U1 executable | XL |
| U3 | u3-oauth-and-token-policies | OAuth clients and token policies | service | In-host extension of the U1 executable | XL |
| U4 | u4-tenant-and-employee-admin | Tenant and employee administration | service | In-host extension of the U1 executable | XL |
| U5 | u5-migration-and-observability | Migration and observability | service | Separate schema migration executable, with pruning and telemetry in the Identity Server executable | L |
| U6 | u6-packaging-and-release-verification | Packaging and release verification | packaging | Distribution and verification for the application and migration job | L |

## U1 · Browser sign-in

Establish the shared host and initial tenant catalog, tenant resolution and membership checks, tenant-bound identity and client registration, and local Authorization Code with PKCE. Establish the audit event submission interface and log the applicable sign-in and registration events. Set up one configured tenant, one seeded user, an authorized admin registration path, a confidential sample web app, and a sample API.

Establish a tenant- and subject-scoped data contract on the Authorization component's shared store for exporting and erasing persisted user-bound grants and token records. Configure the host for cross-replica session continuity with a shared, persistent ASP.NET Core Data Protection key ring and Redis-backed session state.

Verify registration, return to the exact registered callback, token issuance by the shared issuer, successful use with the expected tenant, and denial with a different tenant. Run the real flow with the sample client and API against an isolated database. Verify the host's shared key and session configuration with isolated replica and Redis fixtures. U6 owns the assembled-system failover check.

## U2 · Sign-in and account management

Extend the host with tenant credential policy, lockout, MFA, passkeys, assurance and freshness checks, federation, accessible account flows, invite activation, recovery, privacy operations, consent, and session and revocation controls. Keep opt-in public self-registration outside the first release as agreed. Expose account and provider operations for the administration unit. Submit sanitized sign-in, MFA, and account events through the shared audit interface.

Verify the account flows with seeded tenant fixtures, replaceable messaging providers, and a test identity provider. Exercise grant and session revocation through the shared authorization stores established in U1. U3 verifies opaque-token introspection against equivalent revocation fixtures.

U2 owns the verified personal-data request workflow. It handles Identity records and calls the U1 Authorization store contract using the authorized tenant and subject. Export only permitted data and apply the approved erasure and retention rules. Verify the workflow with seeded grants and token records through the shared contract.

## U3 · OAuth clients and token policies

Extend the first-slice client and token capabilities with SPA, mobile, service and device flows, discovery endpoints and higher-assurance options, client secret rotation, resource and claim policy, and the supported JWT, JWE, opaque token, and refresh behavior. Maintain overlapping issuer signing keys through existing token lifetimes. Expose client and token-policy operations for administration and a shared validation contract for tenant APIs. Submit sanitized client and token events through Audit.

Verify protocol flows and token policies from reference clients, configured issuer keys, and test API resources. The tests can provision their own client fixtures and exercise the U1 sign-in flow.

Persist user-bound grants and token records from the added OAuth flows through the U1 Authorization store. Verify that those records are covered by the same tenant- and subject-scoped export and erasure contract. U2 and U3 test against the shared contract independently.

## U4 · Tenant and employee administration

Deliver tenant provisioning and lifecycle controls, tenant storage-tier moves, tenant users and client management, read-only support, platform admin management, and delegated employee access. Apply the merged tenant admin role with tenant, resource, and operation permissions and the tenant-admin API scope. Reuse shared access-token validation for delegated support. Submit sanitized administrative audit events. Tenant moves use the approved storage-routing boundaries. Schema upgrade and rollback of an environment are U5 responsibilities.

Verify portal and API operations using two isolated tenants, pooled and dedicated data targets, and fixtures for each role. Exercise cross-tenant denials, provisioning retries, credentialless support user creation, recovery from interrupted tenant moves, and employee attribution.

## U5 · Migration and observability

Provide the separate schema migration executable, backup and recovery checks, scheduled pruning across active tenant databases, and telemetry integration for the three log streams, traces, metrics, and alerts. Consume the catalog and component schema migrations. Verify Tier 2 delivery, immutability of accepted audit records, and recovery from interrupted delivery. Authorized viewing, search, and export of all logs belong exclusively to the observability platform.

Verify upgrade, rollback, and pruning with disposable catalog, pooled, and dedicated databases. Use a test collector for redaction, restricted metadata, audit delivery, correlation, and alert verification. Use the configured observability platform in the release rehearsal for access-control and immutability checks.

## U6 · Packaging and release verification

Package the deployable application and the migration job. Provide CI quality checks and repeatable suites for portability, conformance, performance, replica failover, signing-key rotation, migration rehearsal, and launch evidence. Deployment remains on hold pending the release promotion decision.

Verify packaging and CI steps with controlled inputs. In the assembled system, verify that a user who signs in on one replica stays signed in on another after the first replica is stopped. Exercise personal-data export and erasure with records produced by the supported account and OAuth flows. Check the applicable retention rules and confirm that an unrelated tenant's records are untouched. Capture results against the approved readiness targets.

## Sources

- [Approved unit plan](units-generation-questions.md#proposed-decomposition-plan)
- [Approved requirements](../requirements-analysis/requirements.md)
- [Approved user stories](../user-stories/stories.md)
- [Domain components and ownership](../domain-design/components.md)
- [Architecture decisions](../domain-design/decisions.md)
