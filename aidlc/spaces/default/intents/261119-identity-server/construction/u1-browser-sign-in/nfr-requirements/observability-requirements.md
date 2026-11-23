# Browser Sign-in Observability Requirements

| ID | Requirement | Verification |
|---|---|---|
| NFR5.1 | Emit and correlate U1 access, audit and diagnostics with timestamps and trace IDs. Keep restricted client IP and user agent in Tier 1. Redact sensitive URL fields and omit credentials, raw login identifiers, or tokens from audit and diagnostics. | Inspect a collector fixture for valid login, denial, registration and URL redaction cases, including encoded values. Compare restricted and sanitized fields. |
| NFR5.2 | Export traces and metrics with safe attribution and use exemplars where supported. Avoid trace-ID metric labels. Distinguish token errors and sign-in failures. | Verify correlated traces, metrics and signals under controlled failures and measure the latency SLI from server-side request timing. |
| NFR5.3 | Use restricted liveness and readiness results, report failed audit submission, and provide signals for failed sign-ins, token errors and issuer key expiry. | Verify probe response during a dependency outage and show failure signals in a controlled fixture. U5 confirms alerts and operator views in the selected observability platform. |

Authorized viewing, search and export use the observability platform. Partial OTLP rejection is surfaced. Detailed per-event reconciliation and receiver deduplication remain deferred under the approved v1 decision.

## Sources

- [Inception requirements](../../../inception/requirements-analysis/requirements.md)
- [U1 functional specification](../functional-design/functional-spec.md)
- [U1 business rules](../functional-design/rules.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
