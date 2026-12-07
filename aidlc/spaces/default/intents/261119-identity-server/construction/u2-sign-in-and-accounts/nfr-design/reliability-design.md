# U2 Reliability Design

Requirements covered — NFR3.3, NFR3.4, NFR3.5.

## Interrupted password recovery

Commit reset-proof consumption, new credential, incremented credential version and a pending revocation operation in one tenant Identity transaction. Key the operation by tenant, subject and stable operation ID. Return a scoped opaque result reference so an authorized retry can reconcile the same result after losing an acknowledgement, without supplying a new password or repeating the write.

Record the credential version used for each user-bound session and refresh family. Enforce the authoritative current version on cookie reuse, user-bound token issuance and refresh. Serialize final issuance or refresh authorization with credential changes at the tenant-state boundary, or use a conditional version check for the final issuance write. Fail closed when the current version cannot be verified. Old sessions and families stop authorizing when the credential write commits even if physical revocation is pending. A leased worker ends older sessions and refresh families idempotently. Use the saved version cutoff to leave sessions created after recovery intact. Report success only when the revocation step is effective. Already-issued offline JWTs retain their approved expiry.

## Availability and operation recovery

Use bounded timeouts and provider-specific breakers. Recover only work whose boundary is replay-safe or known to have rejected it. Retry with capped backoff and jitter. Handle uncertain messaging acceptance through C06 reconciliation. Preserve failed-tenant isolation and block authorization when required state is unavailable. Store each privacy step checkpoint under the immutable approved revision. Reclaim expired worker claims and confirm effects before repeating a side effect.

Test crashes before and after credential commit, lost responses, mid-revocation reboot and expiry during service recovery. Test that an older session and refresh cannot authorize on another replica after reset. Test mixed-version migration on populated U1 databases and verify restore reconciles unfinished privacy and recovery work before reinstating access. The shared 99.9% availability, five-minute RPO and one-hour RTO remain release rehearsal targets.

## Sources

- [U2 requirements](../nfr-requirements/security-requirements.md), [retention decision](../nfr-requirements/nfr-requirements-questions.md), and [requirements review](../nfr-requirements/reviews/review-01.md)
- [Functional design review](../functional-design/reviews/review-01.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)
