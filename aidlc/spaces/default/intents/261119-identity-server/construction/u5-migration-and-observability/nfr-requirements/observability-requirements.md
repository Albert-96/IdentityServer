# Observability requirements

- **NFR5.1** Emit Tier 1, Tier 2 and Tier 3 once per applicable event with timestamp and originating trace ID. Export Tier 4 metrics and traces without trace IDs in metric labels. Preserve Tier 2 producer IDs and verify retry acceptance is identity-safe.
- **NFR5.2** Keep custody of accepted audit data through transient, permanent, partial and uncertain OTLP outcomes. Record terminal or operator-reconcilable evidence. Never resend a batch reported as partial success. Test repeat delivery, uncertain acknowledgement, restarts and scoped operator access.
- **NFR5.3** Verify alerts for sign-in failures, token errors, key expiry, pruning failures and audit backlog. Show that representative faults emit sanitized Tier 3 outcomes and correlated trace and metric evidence.
