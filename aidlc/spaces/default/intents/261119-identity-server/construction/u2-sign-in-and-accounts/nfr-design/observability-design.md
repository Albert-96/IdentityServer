# U2 Observability Design

Requirements covered — NFR5.1, NFR5.2, NFR10.1.

Collect active sign-in duration and terminal outcome once per transaction. Report eligible success ratio, p95, dependency delay and abandoned transactions separately. Use linked traces to follow resumable worker operations while excluding trace IDs, opaque account identifiers, and raw tenant IDs from metric dimensions. Allow bounded dimensions such as flow and dependency kind.

Route sanitized data through the existing OpenTelemetry streams. Tier 1 applies the approved URL and access redaction, Tier 2 submits the allow-listed C10 event and stable ID, and Tier 3 emits diagnostic classification and safe outcomes. Verify raw credentials, PII, provider payloads and links are absent from exported streams when required. Keep provider and messaging faults separate from local credential denials.

The dashboard shows token and sign-in latency, eligible success, provider availability, recovery backlog by operation, and oldest overdue privacy deletion. Escalate cleanup overdue at 60 minutes through the existing operator route. Require environment-specific windows for dependency and latency alerts. Verify failure and recovery signals from fixture runs and route the shared success and readiness evidence to U6.

## Sources

- [U2 requirements](../nfr-requirements/security-requirements.md), [retention decision](../nfr-requirements/nfr-requirements-questions.md), and [requirements review](../nfr-requirements/reviews/review-01.md)
- [Functional design review](../functional-design/reviews/review-01.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)
