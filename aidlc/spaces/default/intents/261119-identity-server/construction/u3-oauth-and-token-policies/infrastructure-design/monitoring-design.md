# U3 monitoring design

| Signal | Local verification | Qualification when infrastructure is available |
|---|---|---|
| Token latency and outcomes | Check spans, grant labels, timeout and expected rejection classification | Verify p95 below 150 ms at the approved workload and alert on unexpected errors. |
| Replay, rotation and store failures | Check metrics and sanitized logs for dependency faults and rejected attempts | Verify telemetry tracks managed dependency failover and recovery windows. |
| Availability and readiness | Exercise local readiness and liveness checks | Measure 99.9% monthly availability and run the recovery drill. |
| Key expiry | Check event and metric emission using local fixtures | Verify production alert delivery 30 days before expiry. |
| Audit and tracing | Verify C10 correlation and sensitive-field redaction | Wire environment-specific destinations and access controls when hosting is selected. |

Use the [observability design](../nfr-design/observability-design.md) for thresholds and bounded metric dimensions.
