# Browser Sign-in Performance Requirements

| ID | Requirement | Verification |
|---|---|---|
| NFR2.1 | At expected initial peak, p95 token endpoint latency is below 150 ms. | Measure accepted code redemption at the issuer boundary after warm-up. Report latency, throughput and error counts separately. |
| NFR2.2 | At expected initial peak, p95 interactive sign-in is below 500 ms, excluding external provider and human input delay. | Measure Identity Server work across a local browser journey and record the timed server segments and fixture mix. |

Use representative tenants, registered clients and user records. Local functional runs prove correctness. U6 runs production-shaped workload, cold and warm measurements, and reports the environment resources and achieved budget. Defer component millisecond budgets until bottlenecks are measured.

## Sources

- [Inception requirements](../../../inception/requirements-analysis/requirements.md)
- [U1 functional specification](../functional-design/functional-spec.md)
- [U1 business rules](../functional-design/rules.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
