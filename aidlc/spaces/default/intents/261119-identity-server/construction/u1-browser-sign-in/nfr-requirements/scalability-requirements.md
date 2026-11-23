# Browser Sign-in Scalability Requirements

| ID | Requirement | Verification |
|---|---|---|
| NFR3.1 | Size the initial application for 1.2 million users and 100,000 peak sign-ins/hour. Keep the design viable for 12 million users and one million peak sign-ins/hour. | Establish baseline with a documented tenant and workload distribution. U6 compares load, throughput and resource use at the approved targets and identifies saturation points. |
| NFR3.2 | Support at least two stateless application replicas across zones for production. Share required session and key state and retain tenant-qualified storage and cache operations. | Verify two instances can serve a test flow without local session affinity. Validate production topology and remaining infrastructure dependencies at release. |

## Sources

- [Inception requirements](../../../inception/requirements-analysis/requirements.md)
- [U1 functional specification](../functional-design/functional-spec.md)
- [U1 business rules](../functional-design/rules.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
