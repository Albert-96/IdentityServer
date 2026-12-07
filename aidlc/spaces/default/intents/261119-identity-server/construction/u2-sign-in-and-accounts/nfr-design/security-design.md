# U2 Security and Privacy Design

Requirements covered — NFR1.1, NFR1.2, NFR1.3, NFR6.1, NFR6.2.

## Account activation and identity binding

The tenant and protocol transaction established in U1 bind every local and federated request. The tenant-configured C06 adapter checks the approved provider and network destinations and returns a validated issuer and subject. Password setup stays at the organization's IdP for federated activation. Direct activation uses the local credential path. Verify both the unexpired single-use invitation and trusted proof of correspondence to the invitee before committing.

One Identity transaction creates the account or activates the pending account bound to that exact invitation, consumes the proof, and saves the tenant membership and any provider link. A matching active, disabled or unrelated invited account is unchanged. An active account can link a provider only through a separately authenticated flow with recent proof of control of both identities. Protect mutations with CSRF and transaction binding. Update challenge, recovery-code, and proof state conditionally to enforce single use under races. Check tenant and client assurance before issuing a session or authorization.

## Shared Authorization Grant

Use the tenant-scoped Authorization Grant as the durable state for scope grants, refresh authorization and consent revocation. Project that grant and the tenant client registration into the consent UI. Revoke the grant and validate the resulting status at the affected refresh decisions. Ending a session invalidates only families pinned to the ended session. U3 introspection consumes the same grant/session revocation authority. Preserve the accepted offline JWT expiry behavior. Check the current credential version on protected operations as described in [reliability design](reliability-design.md).

## Privacy retention and policy revision

Before accepting new production privacy work, validate an approved policy configuration and two independent positive durations for export files and erasure receipts. Missing or invalid settings make privacy operations unavailable, with a diagnostic for operators. Ordinary sign-in remains available. Test fixtures use distinct short durations and a controllable clock.

Pin each verified request to its tenant, subject, request ID and an immutable approved policy reference or protected snapshot. Both Identity and C09 Authorization use that same revision for every erasure step. New settings apply to new requests. If the pinned revision is missing, withdrawn or fails verification, record reconciliation required and pause before further destructive steps. Resume only when the original approval becomes valid again or an authorized operator reconciles completed effects and explicitly approves remaining work under a new revision. Never switch a partially applied erasure automatically.

| Retained item | Persisted clock origin | Expiry behavior |
| --- | --- | --- |
| Export file | UTC timestamp when the complete encrypted export is committed as ready for retrieval | Deny retrieval at or after its stored expiry. Store protected bytes in the tenant's approved region. Revalidate authorization at retrieval and avoid independent long-lived object URLs. |
| Erasure receipt | UTC timestamp when both Identity and Authorization complete under the approved policy | Store only the approved minimal evidence. Deny receipt retrieval at expiry and delete the expired record. Keep unfinished job state distinct from a completed receipt. |

The ready and completion timestamps are committed once and do not move on retry. Sweep at most every 15 minutes and target physical removal within 60 minutes of expiry while storage is healthy. Report overdue cleanup at 60 minutes, and retain retry work until removal is verified. Expired items remain inaccessible after storage interruption and restore. For split object and metadata storage, keep the pointer until deletion is acknowledged and reclaim abandoned temporary uploads. Exercise authorization and both exact expiry boundaries, policy change between erasure steps, unavailable revisions, missed sweeps, and recovery after expiry.

Use tenant-scoped privileges, encryption in transit and at rest, vault-managed key material and approved restricted audit projections. Review serialized payloads for accidental credentials, personal data and action URLs.

## Sources

- [U2 requirements](../nfr-requirements/security-requirements.md), [retention decision](../nfr-requirements/nfr-requirements-questions.md), and [requirements review](../nfr-requirements/reviews/review-01.md)
- [Functional design review](../functional-design/reviews/review-01.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)
