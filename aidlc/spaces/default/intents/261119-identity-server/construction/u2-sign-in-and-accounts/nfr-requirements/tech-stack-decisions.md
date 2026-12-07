# U2 Technology and Verification Decisions

| ID | Requirement | Verification |
| --- | --- | --- |
| NFR7.1 | Keep the U1 repository pins as the U2 baseline. Use the shared .NET 11 host, ASP.NET Core Identity and OpenIddict issuer, tenant-aware EF Core SQL Server persistence, Redis session services, the existing Angular UI and OpenTelemetry. Select any new package in the implementation plan with a compatibility and maintenance check. | Use locked restore and build. Validate each changed layer using the agreed test-after order. Run existing U1 regressions plus local tests for representative authentication, federation, account and privacy flows. |
| NFR8.1 | Deliver English localization-ready account screens targeting the approved WCAG 2.2 AA criteria. Preserve keyboard interaction, focus, announced states, clear labels and safe preservation of input for retries. | Run automated accessibility checks and manual keyboard, screen-reader, contrast and narrow viewport checks for invite, proof, sign-in, consent and revocation states. |
| NFR10.1 | Measure the inherited goal of at least 99% valid sign-in success excluding user error. Break out delayed or failed external dependencies. Track remediation of critical and high findings against 14 days. The client onboarding time target remains a shared release measure led by U3/U6. | Run mixed local and federated fixture suites. Capture the numerator and eligible denominator plus exclusion categories. Record findings and their age and hand off release-level measurement. |

## Sources

- [Approved requirements](../../../inception/requirements-analysis/requirements.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)
- [U2 functional design](../functional-design/functional-spec.md), [functional design review](../functional-design/reviews/review-01.md) and [retention decision](nfr-requirements-questions.md)
