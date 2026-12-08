# Observability design

Use the [observability requirements](../nfr-requirements/observability-requirements.md).

- **NFR5.1** Route each event to its appropriate OpenTelemetry stream. Use C10 event IDs and redact path and query values before export. Propagate activity context to background jobs and restrict access to request logs.
- **NFR5.2** Chart token latency and errors by grant and approved status class alongside replay rejection, rate limits, database contention and pruning. Use traces and exemplars for investigation. Avoid identifying information in metric labels.
- **NFR5.3** Seed staging alerts for over 1% unexpected token errors or failed valid sign-ins over 10 minutes with at least 100 eligible samples. Exclude expected user and policy outcomes. Enable the 30-day key expiry alert and validate routing and tuning before release.
