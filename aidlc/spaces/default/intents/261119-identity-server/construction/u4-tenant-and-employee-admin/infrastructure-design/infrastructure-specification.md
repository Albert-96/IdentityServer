# U4 infrastructure specification

## Deployment

| Facet | Choice | Rationale |
|---|---|---|
| Compute | Shared issuer and admin host, one local machine for development | Existing portable .NET 11 image. |
| Networking | Separate employee and tenant administrative routes with shared HTTPS issuer | Employee APIs enforce portal client and role authorization. |
| Storage | Existing catalog SQL, pooled tenant SQL and dedicated local test databases | Rehearse using isolated fixtures. Persist approved window, admission generation, source/target fence state and cutover evidence. |
| Environments | Local development now. Representative multi-zone qualification when available. | Preserve the existing deployment hold and deferred provider decision. |
| Sizing | Size each move from its preflight | Agree exact off-hours window and abort point before execution. |

## Infrastructure services

| Service | Role | Configuration | Notes |
|---|---|---|---|
| SQL catalog | Authoritative routing and admission | Increment generation when closing tenant admission. Check fresh generation on reads, writes and jobs. | Persist evidence before changing the active route. |
| SQL tenant stores | Source and destination | Close old-route write fence and drain admitted operations. Record durable per-store copy verification and cutover markers. | Confirm keys, counts and streamed digests of scoped records before reopening. |
| Redis | Shared sessions and coordination | Local isolated namespaces | A stale cache cannot authorize affected-tenant activity. |
| Audit handoff | Recoverable pending event storage | Keep pending tenant events associated with the authoritative copy and include them in verification. Record central exchange and denied outcomes at the platform boundary. | Resume tenant delivery after route reconciliation. |

## Shared infrastructure

| Resource | Owner | Consumer | Boundary |
|---|---|---|---|
| Issuer and routing | U1 | U4 | Shared admission and tenant resolution |
| Deployment packaging and collectors | U5 | Shared host | Existing release hold and C10 delivery |

[Performance design](../nfr-design/performance-design.md) · [Security design](../nfr-design/security-design.md) · [Scalability design](../nfr-design/scalability-design.md) · [Reliability design](../nfr-design/reliability-design.md) · [Logical components](../nfr-design/logical-components.md) · [Functional specification](../functional-design/functional-spec.md) · [Component catalogue](../../../inception/domain-design/components.md) · [Contracts](../../../inception/contract-design/contract-summary.md)
