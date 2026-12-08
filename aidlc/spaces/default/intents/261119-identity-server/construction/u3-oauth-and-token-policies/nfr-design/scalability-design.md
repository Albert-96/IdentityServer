# Scalability design

Use the [scalability requirements](../nfr-requirements/scalability-requirements.md).

- **NFR3.1** Distribute load across stateless replicas and tenant-aware store routing. Size the pooled path against the combined approved token and sign-in rates. Cover representative dedicated placement and hot tenants before sizing the production fleet.
- **NFR3.2** Invalidate metadata snapshots on version change, bound their TTL and revalidate grant-critical policy at issuance. Prune expired state in bounded, tenant-scoped batches. Base scaling on sustained demand, CPU and queueing with database pool and lock pressure as guardrails.
