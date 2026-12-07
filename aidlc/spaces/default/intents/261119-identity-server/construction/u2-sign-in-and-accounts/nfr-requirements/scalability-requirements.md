# U2 Scalability Requirements

| ID | Requirement | Verification |
| --- | --- | --- |
| NFR3.1 | Size the shared host for 1.2 million users and 100,000 peak sign-ins per hour. Design for 12 million users and one million sign-ins per hour. Profile the mixed flow at about 28 and 278 sign-ins per second as planning equivalents, including short bursts and session renewals. | Record the workload mix and where host, Redis or SQL saturates. Measure at two replicas with tenant skew and document capacity evidence for U6. |
| NFR3.2 | Bound candidate sets and page grants, sessions and privacy requests in tenant context. Constrain concurrent expensive credential work and independently cap outbound calls and privacy job work so queues cannot exhaust sign-in capacity. | Verify pagination on large tenants and measure sign-in latency with password work, provider timeouts, and privacy work active together. |
| NFR4.1 | Preserve cross-replica invite, authentication and session continuity through shared durable Identity and Authorization state and the U1 protected session backing. A callback validated on a different replica uses the same binding and expiry rules. | Start on replica A and complete on B. Repeat with replica A stopped after issuing the challenge and with a missing or expired transaction. |

## Sources

- [Approved requirements](../../../inception/requirements-analysis/requirements.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)
- [U2 functional design](../functional-design/functional-spec.md), [functional design review](../functional-design/reviews/review-01.md) and [retention decision](nfr-requirements-questions.md)
