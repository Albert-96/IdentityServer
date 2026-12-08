# Performance design

Use the [performance requirements](../nfr-requirements/performance-requirements.md) and [functional specification](../functional-design/functional-spec.md).

- **NFR2.1** Run the approved open-loop grant mix against two replicas at 100 and 1,000 rps, with device and exchange each representing 5%. Warm up, then hold each rate for 30 minutes. Require correct responses for at least 99.9% of scheduled requests within the run, including legitimate pending polls. Count unexpected throttles, timeouts, transport and server failures against the allowance. Require p95 below 150 ms for successful issuance during the same run, with per-grant breakdown.
- **NFR2.2** Record separate spans for policy and proof validation, tenant database work and token protection. Reuse database pools and immutable versioned registration snapshots. Keep SQL operations indexed by tenant and identifier. Inspect write lock waits and active connections under burst and tenant skew.
- **NFR2.3** Drive sign-in alongside the token benchmark, using server spans to exclude provider delay. Require interactive p95 below 500 ms.
