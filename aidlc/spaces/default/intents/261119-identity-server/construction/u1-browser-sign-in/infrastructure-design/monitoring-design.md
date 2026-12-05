# Browser Sign-in Monitoring Design

## Metrics and goals

| Metric | Source | Threshold or target | Why it matters |
|---|---|---|---|
| Token endpoint latency | Issuer request duration | p95 below 150 ms at approved initial peak | Measures issuer response performance. |
| Interactive sign-in latency | Server spans through tenant discovery and local credential success | p95 below 500 ms, excluding user think time and external provider time | Measures service work visible to the browser flow. |
| Synthetic availability | Scheduled issuer and protected-resource journey in the monitoring network | At least 99.9% successful scheduled opportunities per month | Detects failures that a coarse host probe misses. |
| Readiness and throttle dependency failures | Internal probes, SQL Server and Redis metrics | Compare against the expected healthy state | Stops traffic routing to instances without critical dependencies. |
| Audit submission and collector rejection | Audit and ServiceOperations delivery metrics | Surface every partial or failed delivery signal | Identifies audit records that may need recovery. |

The production availability probe uses a dedicated synthetic tenant, low-privilege client and user, and a dedicated read-only probe resource. Its vault-scoped credentials cannot administer the product or access customer resources. Measure scheduled successes against scheduled opportunities in each calendar month and report monitoring gaps explicitly. U6 verifies deployment-shaped failover separately.

## Alerts

| Alert | Condition | Severity | Routes to |
|---|---|---|---|
| Identity Server unavailable | Consecutive trusted synthetic check failures or exhausted availability error budget | High | ServiceOperations |
| Sign-in or issuance degraded | Elevated safe failure signals or sustained latency target breach | High | ServiceOperations |
| Key expiry approaching | 30 days before issuer key expiry under the approved baseline | Warning | Key owner |
| Audit delivery incomplete | Partial acceptance, blocked export, or unrecoverable delivery result | High | ServiceOperations with audit visibility |
| Shared state unavailable | Readiness degradation or failure of shared enforcement dependencies | High | Infrastructure owner |

## Logs and tracing

| Signal | Collection | Access and verification |
|---|---|---|
| Tier 1 access | OTLP with redacted route and approved access fields | Restrict client IP and user agent to Tier 1. |
| Tier 2 audit | OTLP with sanitized event schema and stable event identifiers | Protect accepted records in the observability platform and surface delivery failures. |
| Tier 3 diagnostics | OTLP with sanitized safe classifications | Validate that credentials, raw identities and token values are absent. |
| Traces and metrics | Correlated OpenTelemetry signals | Use bounded metrics and trace exemplars. Restrict investigation data by role. |

Dashboards show sign-in and token latency, availability and errors, Redis and SQL Server health, key expiry and audit delivery health. Authorized viewing, search and export for logs remain in the observability platform.

## Sources

- [Performance design](../nfr-design/performance-design.md)
- [Security design](../nfr-design/security-design.md)
- [Scalability design](../nfr-design/scalability-design.md)
- [Reliability design](../nfr-design/reliability-design.md)
- [Observability design](../nfr-design/observability-design.md)
- [Logical components](../nfr-design/logical-components.md)
- [Functional specification](../functional-design/functional-spec.md)
- [Domain components](../../../inception/domain-design/components.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
