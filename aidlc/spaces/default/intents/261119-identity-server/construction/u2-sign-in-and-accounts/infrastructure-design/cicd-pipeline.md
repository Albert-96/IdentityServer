# U2 Build and Release Verification Design

| Stage | Verification | Result required |
| --- | --- | --- |
| Reproduce the build | Use the repository's pinned .NET and UI tooling. Restore locked dependencies, build, lint and scan the source and resulting image in the release workflow. Capture the commit, dependency graph and image digest. | Build succeeds against the declared toolchain, and the image and test results are reproducible. |
| Check account changes by layer | Exercise U2 account behavior, cross-tenant isolation, local and external invitation branches, and existing account cases. Use isolated SQL, Redis, a controlled OIDC provider and test message delivery. Check keyboard, screen-reader and contrast coverage for U2 account screens. | U1 regression and U2 unit, integration, browser and accessibility results cover accepted, denied and interrupted paths. |
| Recover a reset after a lost response | Supply a protected, expiring status handle before the reset proof is consumed. Bind it to the exact tenant, request and authorized recovery attempt. Verify the pending and completed result with that handle across replicas. | A lost response can be checked without repeating the password write, reusing a consumed proof or exposing account information. |
| Verify staged migration and rollout | Expand the schema first. An existing valid session or family may use the baseline only if reliably mapped to the same tenant subject at version zero. Invalidate ambiguous legacy state. Upgrade every serving reader before enabling credential-version writers. | U1 sessions with a reliable baseline continue until expiry or reset. After version advance, no instance that lacks enforcement receives protected traffic. |
| Rehearse rollback | Before writers enable, reverse the reader rollout only while issuance and persistence remain compatible. After writes advance versions, route only to builds that enforce current versions. Disable new reset operations if needed while preserving enforcement and use forward repair. | Recovery retains the version authority and tests that older sessions and families cannot authorize. |
| Rehearse privacy restore | Stage snapshots in quarantine. Load independently recoverable, policy-approved erasure replay evidence newer than the backup checkpoint, reapply or suppress those records, and validate object expiry and subject isolation before reopening. | A backup from before a completed erasure does not make erased data available. Missing evidence keeps the affected restore isolated. |
| Validate privacy configuration | Use separate test durations, verify read denial at both expiry boundaries, delayed cleanup and recovery, and confirm retries preserve the authorized revision after config changes. | Production privacy remains disabled until it has the two approved durations and the validated policy binding. Normal sign-in remains usable. |
| Promote only through release authorization | Use the same image with environment-bound secrets and configuration. Preserve the deployment hold. U6 retains the integrated conformance, package and recovery evidence. | Release readiness is established separately from this U2 design. |

Keep signing and provider credentials out of pipeline artifacts. Test with disposable credentials and verification tenants. Configure collector, restore policy and escalation destinations only when the operational owners choose the target environment.

## Sources

- [U2 non-functional design](../nfr-design/security-design.md), [reliability design](../nfr-design/reliability-design.md), and [review](../nfr-design/reviews/review-01.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md) and [unit definitions](../../../inception/units-generation/unit-of-work.md)
