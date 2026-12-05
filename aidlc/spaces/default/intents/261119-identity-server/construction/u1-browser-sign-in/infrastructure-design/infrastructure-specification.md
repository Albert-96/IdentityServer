# Browser Sign-in Infrastructure Specification

## Deployment

| Facet | Choice | Rationale |
|---|---|---|
| Compute | One versioned ASP.NET Core container image with the Angular UI assets. Use one isolated local host for the first complete flow, and use two test replicas for shared-state verification. | Preserves the one-application model for self-hosted and cloud deployments. |
| Network | HTTPS public issuer at a configured origin behind trusted ingress. Restrict probes and backing services to internal networks. Limit egress to approved providers and telemetry endpoints. | Pins trust boundaries and keeps database, Redis and probe endpoints outside public API access. |
| Storage | SQL Server tenant catalog and pooled database with tenant-qualified routes. Provision dedicated test targets later for migration and isolation checks. | Reuses the approved tenant and storage model. |
| Environments | Disposable development and verification dependencies. Use the same production build artifact with environment-specific configuration and secret references. Provider, region and production rollout are deferred. | Supports local and cloud portability within the current deployment hold. |
| Provisioning | Specify a reproducible local application, SQL Server, Redis, key storage and test collector topology. Materialize required setup under the Code Generation plan. Bind the same image to equivalent self-hosted or cloud services when the target is selected. | Enables end-to-end checking while preserving the release decision. |
| Sizing | Measure the first slice and set separate capacity controls for application, SQL Server and Redis. Plan at least two app replicas in separate production zones after target selection. | Keeps cost and resource allocation grounded in workload measurements. |
| Tooling preconditions | The observed workstation has .NET SDK 10.0.401 and Node.js 24.18.0. The plan requires a stable .NET 11 SDK. No Docker or Podman command or matching local SQL Server or Redis service was detected. | Establish the approved SDK and an isolated supported SQL Server and Redis test environment before claiming a full local browser run. |

## Infrastructure Services

| Service | Role | Configuration | Notes |
|---|---|---|---|
| Reverse proxy and DNS | load-balancer and DNS | Fixed issuer origin, HTTPS, approved forwarded-header sources, coarse unauthenticated ingress limits | Internal probes and data ports stay restricted. |
| SQL Server | database | Separate catalog and tenant databases, isolated test credentials, bounded pools and protected connections | U5 provides versioned migration and backup/restore checks. |
| Redis | cache and coordination store | Per-deployment session namespace and bounded shared counters for login and token throttling across replicas | Use a protected namespace and expiry for counters and session state. If enforcement cannot be verified, return a controlled unavailable response for credential and token operations. Ingress retains coarse limits. |
| Key and secret store | secret storage | Persistent shared Data Protection key ring per environment, scoped issuer signing material and service secrets | Replicas share only the deployment's keys. Use locally generated, disposable credentials for development. |
| OTLP collector | telemetry | Authenticated private endpoint and separate log categories | Local tests may attach a fixture collector. The selected observability platform owns authorized log access. |
| Fixture hosts | local verification | Server-rendered confidential test client and sample resource API, plus an isolated tenant and browser credentials | The production application image excludes the fixture hosts and data. |

## Shared Infrastructure

| Shared Resource | Owner Unit | Consumer Units | Access Boundary |
|---|---|---|---|
| Catalog and tenant route interfaces | U1 · Tenant | U2–U5 | In-host Tenant service returns trusted routes. Database access uses scoped credentials and verified tenant context. |
| Signing and session material | U1 · Identity host | U1–U4, U6 verification | Restrict key access to authorized application identities. Publish public signing material through the issuer. |
| Telemetry delivery | U5 · ServiceOperations | U1–U4, U6 verification | Producers submit allow-listed events. The authenticated collector is the in-network destination. |
| Build and migration artifacts | U1–U5 producers | U6 | Version and bind artifacts and evidence to their source revision and digests. |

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
