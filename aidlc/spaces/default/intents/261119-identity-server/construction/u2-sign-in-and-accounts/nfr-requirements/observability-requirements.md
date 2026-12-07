# U2 Observability Requirements

| ID | Requirement | Verification |
| --- | --- | --- |
| NFR5.1 | Publish allow-listed C10 audit events for U2 sign-in, factor and revocation outcomes. Keep each logical event stable across retries. Omit unknown user identifiers and exclude credentials, raw PII, provider payloads and sensitive account action URLs from exported logs. | Inspect traces and log records for representative success and denial, including encoded sensitive URL values. Confirm stable event identities and UTC time and trace correlation. |
| NFR5.2 | Record bounded-dimension metrics for sign-in latency and outcomes, provider and messaging failure, durable recovery backlog and failed privacy expiry work. Track total eligible sign-ins, time to recover interrupted work and age of scheduled cleanup. Alert operators to stuck queues and persistent failures using environment-configured thresholds. | Assert metrics at failure and recovery transitions. Confirm user identifiers, tenant identifiers with unbounded cardinality, raw URLs and trace identifiers are excluded as metric dimensions. Verify an injected stale job shows up on the dashboard and raises the configured signal. |

## Sources

- [Approved requirements](../../../inception/requirements-analysis/requirements.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)
- [U2 functional design](../functional-design/functional-spec.md), [functional design review](../functional-design/reviews/review-01.md) and [retention decision](nfr-requirements-questions.md)
