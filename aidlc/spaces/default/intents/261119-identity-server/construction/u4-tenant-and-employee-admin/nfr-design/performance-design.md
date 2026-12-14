# Performance design

- **NFR2.1** Exercise baseline and move workloads on two replicas. Measure successful sign-ins and token requests separately against p95 targets of 500 ms excluding external IdP time and 150 ms respectively. Report unexpected failures and expected maintenance denials separately. Confirm unaffected tenants stay within the approved targets.
- **NFR2.2** Use the preflight inventory and observed copy, drain and validation rates to forecast downtime. Record the agreed time window and timezone, estimated duration, rollback decision point and actual pause. Skip starting if the approved window or capacity assumptions no longer hold.

[Performance requirements](../nfr-requirements/performance-requirements.md) · [Functional specification](../functional-design/functional-spec.md)
