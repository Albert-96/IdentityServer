# Performance requirements

- **NFR2.1** During tenant provisioning and storage moves, test a concurrent representative sign-in workload and preserve p95 sign-in below 500 ms excluding external provider delay and p95 token latency below 150 ms at the approved peak. Report results separately for affected and unaffected tenants.
- **NFR2.2** Before each move, record estimated data volume, expected copy and validation time, expected write-pause duration and an abort or recovery point. Obtain approval for the tenant’s window. Compare actual timings against that approval. Provisioning new pooled tenants stays online.

Use the [functional specification](../functional-design/functional-spec.md) and [requirements](../../../inception/requirements-analysis/requirements.md).
