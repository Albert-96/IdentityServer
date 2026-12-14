# Observability requirements

- **NFR5.1** Produce sanitized official Tier 2 events through C10 with stable event identity, permitted employee actor, target tenant where applicable, action, outcome and trace correlation. Verify pre-acceptance failure recovery preserves the event without repeating the underlying mutation.
- **NFR5.2** Measure provisioning and move duration by phase, planned versus actual write pause, move failures and recovery backlog. Alert on a window at risk before the approved abort or recovery point and surface unresolved audit delivery failures. Exclude tenant IDs from metric labels and preserve cross-service traces.
