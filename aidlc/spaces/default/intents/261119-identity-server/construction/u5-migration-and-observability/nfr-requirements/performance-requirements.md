# Performance requirements

- **NFR2.1** Under the approved workload, verify p95 token latency below 150 ms and interactive sign-in below 500 ms excluding external provider delay while telemetry and pruning run. Count unexpected timeouts and failures separately. Compare the same workload with and without background jobs.
- **NFR2.2** Measure per-target schema upgrade and prune durations, SQL blocking and delivery lag. Bound background concurrency and prevent maintenance from exceeding its approved window without an operator-visible outcome.

[Functional specification](../functional-design/functional-spec.md) · [Inception requirements](../../../inception/requirements-analysis/requirements.md)
