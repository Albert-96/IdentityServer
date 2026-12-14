# U5 infrastructure specification

## Deployment

| Facet | Choice | Rationale |
|---|---|---|
| Compute | Shared portable host and separate migration executable | The operator runs schema upgrades after following the backup SOP. |
| Network | Local SQL, Redis and a local OTLP test receiver for verification | Production uses private authenticated routes and external secrets. |
| Storage | Catalog, pooled and separately addressable dedicated SQL targets | Verify manifest, target, exclusive lock, restart and journal reconciliation using disposable targets. |
| Delivery storage | Bounded durable SQL audit spool | Keep pending and unresolved records until operator reconciliation. Prevent duplicate acceptance by producer event ID. |
| Incident signal | Local host operational log and independent process/health probe | Route audit degradation through a path independent of audit SQL and OTLP. Require production monitoring to detect the signal and alert an operator. |

## Infrastructure services

| Service | Role | Configuration | Notes |
|---|---|---|---|
| SQL Server | Migration and tenant pruning | Distinct scoped credentials. Use authoritative tenant admission and a store-side generation or write fence through prune commit. | An expired lease cannot authorize mutation. Validate unexpired dependents. |
| Audit spool | Durable event custody | Apply a bounded post-commit submission timeout. Rejected acceptance cannot roll back business changes. | Track operation health and original event ID when permitted. |
| OTLP receiver and storage | Export and search | Verify authenticated transport, distinct effective retention settings per stream, scoped query/export and immutable accepted audit records. | Collect local evidence with a synthetic receiver. Qualify production controls after provider selection. |

[Performance design](../nfr-design/performance-design.md) · [Security design](../nfr-design/security-design.md) · [Scalability design](../nfr-design/scalability-design.md) · [Reliability design](../nfr-design/reliability-design.md) · [Logical components](../nfr-design/logical-components.md) · [Functional specification](../functional-design/functional-spec.md) · [Components](../../../inception/domain-design/components.md) · [Shared contracts](../../../inception/contract-design/contract-summary.md)
