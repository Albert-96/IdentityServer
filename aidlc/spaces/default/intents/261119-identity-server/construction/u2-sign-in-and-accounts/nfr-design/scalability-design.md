# U2 Scalability Design

Requirements covered — NFR3.1, NFR3.2, NFR4.1.

Reuse the shared issuer and provision at least two stateless replicas. Validate that a sign-in begun on one replica can finish on another with the same validated binding and expiry. Keep durable account, challenge and job state in the tenant-routed SQL store and use the approved shared Redis session backing. Check the currently approved storage route before tenant work and separate pooled and dedicated workload measurements.

Benchmark 1.2 million users and 100,000 hourly sign-ins initially and design for 12 million and one million hourly. Test tenant-skewed bursts rather than sizing from the hourly averages alone. Establish separate bounded execution budgets for password work, provider requests, messaging and privacy jobs. Use fair scheduling for shared background capacity and bounded page sizes. Scale issuer replicas when measured interactive pressure rises and the data stores have headroom. Tune or scale the constrained tenant route first when connection waits or storage capacity dominate.

## Sources

- [U2 requirements](../nfr-requirements/security-requirements.md), [retention decision](../nfr-requirements/nfr-requirements-questions.md), and [requirements review](../nfr-requirements/reviews/review-01.md)
- [Functional design review](../functional-design/reviews/review-01.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)
