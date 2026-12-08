# Scalability requirements

- **NFR3.1** Verify sizing against 1.2 million users and 100,000 peak sign-ins/hour initially and 12 million users and 1 million sign-ins/hour at the design horizon. Combine this with the approved token traffic profile when sizing shared dependencies.
- **NFR3.2** Exercise horizontal scaling across zones, tenant skew and concurrent refresh and device activity. Measure token-store write contention, pruning lag, metadata cache hit rate and invalidation effects across replicas.
