# Browser Sign-in NFR Decisions

The approved requirements already provide the token and sign-in latency, availability, initial capacity, recovery, and accessibility targets. The prior deployment and design decisions specify the shared ASP.NET Core application, .NET 11, Angular, and PrimeNG v21. Use the approved scoped controls and verify compatibility before pinning dependencies. Production hosting, provider and rollout configuration remain infrastructure and delivery decisions.

## Q1. What quality targets apply to the first browser sign-in slice?

A. Inherit the approved project targets and measure the U1-specific results, with full production-shaped launch verification in U6.
B. Negotiate different release targets for the browser flow.
X. Other (please specify)

[Answer]: A. The approved requirements and Bolt plan already specify the targets and the integrated release verification responsibilities.

## Sources

- [Inception requirements](../../../inception/requirements-analysis/requirements.md)
- [U1 functional specification](../functional-design/functional-spec.md)
- [U1 business rules](../functional-design/rules.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
