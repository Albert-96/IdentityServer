# U4 monitoring design

| Metric or alert | Condition | Response |
|---|---|---|
| Move window risk | Available time below recorded rollback or recovery estimate | Alert move operator and keep affected tenant closed until route integrity is confirmed. |
| Stale generation or unexpected route rejection | Any attempted bypass or inconsistent cutover evidence | Record safe identifiers and escalate to the operator. |
| Audit handoff | Retry budget exhausted or events pending beyond configured operational target | Verify custody and resume delivery from the authoritative location. |
| Success and latency | Track healthy eligible sign-in and token requests independently of maintenance denials | Compare p95 with approved targets and report affected-tenant downtime separately. |

Use shared OpenTelemetry collection, protected Tier 2 data and trace correlation. [Observability design](../nfr-design/observability-design.md)
