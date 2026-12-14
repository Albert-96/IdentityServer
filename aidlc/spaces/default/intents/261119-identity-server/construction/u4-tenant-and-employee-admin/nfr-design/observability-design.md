# Observability design

- **NFR5.1** Store stable C10 intent in the same database transaction as a covered mutation. Submit after commit through a recoverable worker. Preserve the event until C10 acceptance or an operator-visible failure. Use stable IDs on retries, and test that replay cannot repeat the mutation. Apply the existing privacy rules to history, event fields and failures.
- **NFR5.2** Record phase duration, admission denial counts, drain completion, actual outage, remaining time and audit backlog. Alert when remaining time is less than the recovery estimate and when audit delivery exceeds its retry budget. Correlate traces without tenant IDs in metric labels.

[Observability requirements](../nfr-requirements/observability-requirements.md)
