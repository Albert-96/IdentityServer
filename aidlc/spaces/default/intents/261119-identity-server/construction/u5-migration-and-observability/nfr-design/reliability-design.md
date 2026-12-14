# Reliability design

- **NFR3.3** Audit exporter failure leaves the issuer and administrative operations available. Allow sensitive changes even if the durable audit handoff fails. Use a bounded persistence attempt so audit failure cannot hold the request open indefinitely. Report rejection as a distinct operational incident via an independent health or monitoring path. Treat an unsaved event as missing, never as accepted or recoverable. Test both collector-only and durable storage failure.
- **NFR3.4** Bootstrap a versioned journal under a physical-target lock, capture target identity and manifest hash, and compare recorded steps with native migration history on restart. Resume only from a verified predecessor. Surface uncertain state as recovery-required.
- **NFR4.1** Exercise multi-replica prune ownership, stale route and tenant move. A pruner without authoritative admission does no work for that tenant. Use an independent target scope and commit only while current admission is valid.
- **NFR9.1** The operator creates backups under the SOP. Apply the separate executable to local catalog, pooled and dedicated fixtures and rehearse restore and host compatibility checks. Verify schema parity before release.

[Reliability requirements](../nfr-requirements/reliability-requirements.md) · [Audit availability decision](nfr-design-questions.md)
