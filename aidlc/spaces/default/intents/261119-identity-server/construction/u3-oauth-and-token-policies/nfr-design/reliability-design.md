# Reliability design

Use the [reliability requirements](../nfr-requirements/reliability-requirements.md).

- **NFR3.3** Spread replicas and state dependencies across fault domains. Verify a zone outage and recovery against 99.9% monthly availability, five-minute RPO and one-hour RTO. On restore from a stale point, keep affected tenant grants and token use closed until authoritative revocation and consumption state is restored or affected credentials are invalidated. Include pre-rotation and pre-revocation restore drills.
- **NFR4.1** Share Data Protection keys, Redis and the authoritative authorization store across replicas. Mark critical dependencies in readiness. Bound read retries by request deadline. Treat commit timeouts as ambiguous and reconcile durable state before retrying a non-idempotent operation.
- **NFR4.2** Publish next public key, verify discovery and JWKS propagation then enable signing. Retain covering keys through the last token expiry and test rollback and emergency rollover.
- **NFR9.1** Validate backup and migration across the catalog, pooled and active dedicated databases with one release version. Verify that the runtime image, backup, migration and rollback artifacts agree on schema and runtime compatibility.
