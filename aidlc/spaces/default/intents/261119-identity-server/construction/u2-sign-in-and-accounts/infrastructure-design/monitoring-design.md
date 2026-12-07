# U2 Infrastructure Monitoring

## Metrics and KPIs

| Metric | Source | Threshold | Why it matters |
| --- | --- | --- | --- |
| Active sign-in p95 and valid success | Issuer transaction result | <500 ms p95 and ≥99% valid success at expected load | Detect degraded issuer performance while keeping external dependency time visible separately. |
| Token endpoint p95 | Issuer request | <150 ms at expected load | Detect authorization store or concurrent account workload contention. |
| Provider and messaging failure | Trusted adapter spans | Deployment-configured sustained fault threshold | Detect a localized integration problem without revealing provider credentials or user data. |
| Oldest overdue privacy cleanup | Worker and protected store | Alert at 60 minutes after expiry | Detect expired data still awaiting physical removal. |
| Restore reconciliation watermark | Recovery process | Any missing predecessor or incomplete reconciliation before opening traffic | Prevent available data from reopening before completed erasures and expiry are reconciled. |
| Credential enforcement rollout | Readiness checks and deployment inventory | All serving replicas enforce current version before reset writes enable | Detect incompatible replicas and unsafe rollback before they serve protected actions. |

## Alerts

| Alert | Condition | Severity | Routes to |
| --- | --- | --- | --- |
| Recovery worker stuck | Pending operation age exceeds environment recovery threshold | Action required | Identity operator |
| Privacy artifact cleanup overdue | Oldest expired item exceeds 60 minutes | Action required | Privacy and storage operators |
| Unsafe restore or version mismatch | Workload tries to open traffic without verified restore or reader compatibility check | Urgent | Platform and identity operators |
| External dependency unavailable | Sustained failures or repeated circuit opening | Investigate | Integration operator |

## SLIs and SLOs

| SLI | SLO target | Measurement window |
| --- | --- | --- |
| Shared issuer availability | 99.9% | Monthly |
| Eligible sign-in success | At least 99% | Expected-peak benchmark and rolling operations view |
| Active issuer sign-in and token latency | p95 <500 ms and <150 ms respectively | Expected-peak benchmark, segmented production observation |
| Recoverability | Five-minute RPO and one-hour RTO | Production-shaped release rehearsal |

## Logs and Tracing

Use the current authenticated OTLP boundary. Correlate active issuer and resumed-work spans through trace context. Put controlled failure reasons and operation categories in alerts and dashboards. Keep raw links, user information, tokens, credentials and trace IDs out of metric labels, and keep credentials and other prohibited content out of exported logs.

## Sources

- [U2 non-functional design](../nfr-design/security-design.md), [reliability design](../nfr-design/reliability-design.md), and [review](../nfr-design/reviews/review-01.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md) and [unit definitions](../../../inception/units-generation/unit-of-work.md)
