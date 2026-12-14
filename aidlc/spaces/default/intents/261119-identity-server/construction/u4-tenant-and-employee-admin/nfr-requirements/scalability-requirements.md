# Scalability requirements

- **NFR3.1** Verify tenant provisioning and movement do not exhaust data access capacity needed for the stated project workload. Exercise one large and multiple small tenants, both pooled and dedicated routes, and concurrent administrator requests across two stateless replicas.
- **NFR3.2** Record the per-move copy volume, rate, batch progress and impact on unrelated tenant traffic. Bound concurrent maintenance by verified source and destination capacity.
