# U2 Reliability Requirements

| ID | Requirement | Verification |
| --- | --- | --- |
| NFR3.3 | Inherit the shared 99.9% monthly availability, RPO 5 minutes and RTO 1 hour targets. Plan for at least two stateless issuer replicas. Bound dependency calls and allow healthy tenant and login paths to continue during localized federation or messaging failure. | Run targeted SQL, Redis, provider and messaging fault tests. U6 rehearses availability and recovery targets on the release candidate. |
| NFR3.4 | Commit reset-proof consumption, credential version advancement, and durable revocation work together. Immediately deny old-version session and refresh use while revocation finishes. Resume the same operation idempotently after a crash, retry or lost acknowledgement, and report success only when revocation is effective. | Inject crashes before and after the Identity commit and while Authorization work is in progress. Verify the old password and older session and refresh state fail after the commit across replicas. Verify one reset and one logical revocation result. |
| NFR3.5 | Make invite redemption, email confirmations, consent revocation, and privacy cleanup safe under concurrency and retries. Save explicit progress for cross-store privacy operations. Preserve C06 delivery identity and surface ambiguous delivery for reconciliation. | Exercise duplicate submits, expiring work, concurrent redemption, uncertain provider delivery, and crash and resume after the first store succeeds. |
| NFR9.1 | Keep U2 in the existing application image and provide ordered, compatible schema changes for the separate migration job. Validate migration on disposable catalog and pooled databases, and representative dedicated routing. Capture production-shaped backup and rollback evidence in U5/U6. | Rehearse the upgrade against populated U1 data, check schema compatibility and route ownership, and document rollback or forward-repair prerequisites. |

## Sources

- [Approved requirements](../../../inception/requirements-analysis/requirements.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)
- [U2 functional design](../functional-design/functional-spec.md), [functional design review](../functional-design/reviews/review-01.md) and [retention decision](nfr-requirements-questions.md)
