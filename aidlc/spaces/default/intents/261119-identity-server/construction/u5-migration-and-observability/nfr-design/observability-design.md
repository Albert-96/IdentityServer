# Observability design

- **NFR5.1** Pass producer event identity into the audit spool unchanged. Acknowledge audit acceptance only after durable persistence. Use a unique event ID and compare immutable payload on duplicate submission. Tier 1 includes redacted host, path and query, IP, user agent, method, status and measurable sizes. Propagate timestamps and activity across logs, jobs, traces and metric exemplars.
- **NFR5.2** Persist audit state as pending, accepted, partial, uncertain or permanently rejected. A transient transport error stays pending when non-delivery is established. Partial response retains batch membership, counts and operator evidence without automatic replay. Preserve uncertain acknowledgement for reconciliation. On full or unavailable storage, reject audit submission explicitly, leave business operation availability intact, and report an independent operational incident.
- **NFR5.3** Keep process liveness and issuer readiness distinct from audit health. Expose degraded telemetry health and alert on saturation, permanent rejection, prune failures, unexpected auth errors and key expiry. Verify alerts without exposing raw data.

[Observability requirements](../nfr-requirements/observability-requirements.md)
