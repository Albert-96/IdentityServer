# U3 Infrastructure Design questions

## Q1. Environment for the 1,000 requests/second capacity test

The current sandbox can verify functionality. The approved design-horizon benchmark also needs representative shared SQL and Redis, multiple replicas, and controlled failover. Production provider, region, and rollout remain deferred.

Should the design target a disposable self-hosted multi-replica verification environment, or is there an existing shared staging environment sized for this benchmark and failover testing?

[Answer]: Use the local computer for current verification. Defer the peak capacity benchmark and infrastructure failover tests until representative infrastructure is available.
