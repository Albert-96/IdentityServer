# Observability requirements

- **NFR5.1** Emit OpenTelemetry Tier 1 request, Tier 2 audit and Tier 3 operational log records once per event, with timestamps and trace IDs. Restrict request-log access and retention. Test redaction of secrets in encoded and unencoded paths and queries. Preserve C10 event IDs and correlate permitted issuance, revocation and support outcomes.
- **NFR5.2** Record latency and outcomes by bounded grant type and route, plus replay rejection, throttling, rotation failures and store health. Use trace exemplars where supported and exclude trace IDs, tenant IDs and subjects from metric labels.
- **NFR5.3** Verify health and readiness and alert on token errors, failed sign-ins and key expiry. Chart rolling availability, p95 request latency, grant errors and pruning lag.
