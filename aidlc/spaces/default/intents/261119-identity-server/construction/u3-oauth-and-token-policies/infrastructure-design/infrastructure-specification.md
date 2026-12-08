# U3 infrastructure specification

## Deployment

| Facet | Choice | Rationale |
|---|---|---|
| Compute | Existing ASP.NET Core host on the developer computer | U3 extends the shared issuer. No separate service or provisioning is required. |
| Networking | Local HTTPS issuer and loopback development dependencies | All test clients use the configured issuer. Keep service ports local. |
| Storage | Shared SQL Server authorization stores and Redis through the existing local configuration | Preserve tenant routing and the distinction between durable authorization state and shared coordination. |
| Environments | Developer computer now. Multi-replica environment deferred. | Capacity and platform failover require representative infrastructure. |
| Configuration | Use existing local settings and stored development secrets | Preserve environment-configured packaging with no secrets in source. |
| Sizing | Local functional workloads only | Retain the approved 100 and 1,000 requests/second test profiles for later execution. |

## Infrastructure services

| Service | Role | Configuration | Notes |
|---|---|---|---|
| SQL Server | Durable authorization store | Existing tenant-aware database routing used by the host | Use isolated test data for concurrent grants and state transitions. |
| Redis | Sessions and replay coordination | Existing local Redis with isolated test namespace | Validate dependency failure handling locally. Defer failover qualification. |
| Key provider | Signing and encryption material | Existing local development configuration | Production key custody and rotation rehearsal require the target platform. |

## Shared infrastructure

| Shared resource | Owner | Consumers | Access boundary |
|---|---|---|---|
| Host and authorization storage | U1 | U3 issuer and resource adapters | Use shared tenant-aware services and the authorization data contract. |
| Release image and migrations | U5 | Shared host including U3 | Use the existing build contract and isolated migration process. |

[Performance](../nfr-design/performance-design.md) · [Security](../nfr-design/security-design.md) · [Scalability](../nfr-design/scalability-design.md) · [Reliability](../nfr-design/reliability-design.md) · [Logical components](../nfr-design/logical-components.md) · [Component catalogue](../../../inception/domain-design/components.md) · [Functional specification](../functional-design/functional-spec.md) · [Contracts](../../../inception/contract-design/contract-summary.md)
