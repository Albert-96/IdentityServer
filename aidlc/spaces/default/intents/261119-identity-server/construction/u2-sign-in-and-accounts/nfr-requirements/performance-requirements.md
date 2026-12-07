# U2 Performance Requirements

| ID | Requirement | Verification |
| --- | --- | --- |
| NFR2.1 | At the expected peak load, keep p95 interactive issuer processing below 500 ms. Measure active issuer processing across local sign-in and separately across federation and MFA steps. Record external provider time separately and exclude user think time. | Exercise mixed local, federated, passkey, MFA, consent, success and denial runs. Report per-flow p95, failure rate, runtime resources and dependency latency under warm and cold conditions. |
| NFR2.2 | Keep p95 token-endpoint latency below 150 ms under the expected peak with concurrent account changes, consent and revocation activity. Bound password-hashing concurrency without weakening the approved password policy. | Run the U1 token flow as a concurrent regression. Capture authorization-store latency, credential work queue depth, lockout contention and p95 before and during load. |

## Sources

- [Approved requirements](../../../inception/requirements-analysis/requirements.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)
- [U2 functional design](../functional-design/functional-spec.md), [functional design review](../functional-design/reviews/review-01.md) and [retention decision](nfr-requirements-questions.md)
