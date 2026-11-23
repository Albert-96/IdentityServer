## Review

**Verdict:** READY
**Reviewer:** aidlc-architecture-reviewer-agent
**Date:** 2026-11-21T17:38:22Z
**Iteration:** 1
**Verdict Dictated:** no

### Findings

| ID | Severity | Location | Finding | Required action | Status |
|---|---|---|---|---|---|
| R-01 | Major | aidlc/spaces/default/intents/261119-identity-server/inception/contract-design/contract-summary.md > C02 ProviderInput and ClientInput, C06 Federation, C07 Client and resource policies | Authorized tenant admins can supply an OIDC issuer URL and client JWKS URL. The corresponding server-side discovery and key retrieval contracts do not constrain outbound destinations. Validating issuer and audience after discovery does not enforce a deployment's outbound trust boundary. | Define the approved outbound policy for tenant-configured identity providers and JWKS, including redirect and resolved destination checks. Identify how self-hosted deployments can authorize intended internal providers while preserving the platform's network boundaries. | Resolved (reviewer) |
| R-02 | Major | aidlc/spaces/default/intents/261119-identity-server/inception/contract-design/contract-summary.md > C10 Tier 2 audit submission and C11 Observability export | A stable event ID enables deduplication only if a receiver honors it. C11 does not say how Audit handles a partially accepted batch or a lost acknowledgement while preserving FR27 recovery and single-event recording. Standard OTLP partial success reports rejection counts with no record IDs and forbids retrying that request. [OTLP specification](https://opentelemetry.io/docs/specs/otlp/#partial-success) | Define durable acceptance and replay deduplication for Tier 2. Specify how partial rejection is surfaced for recovery and how ambiguous acknowledgements are tested without duplicating accepted events. | Unresolved |
| R-03 | Minor | aidlc/spaces/default/intents/261119-identity-server/inception/contract-design/contract-summary.md > C02 rotateClientSecret and Client response | The one-time secret operation tells a caller to check client status and follow the credential recovery procedure after an ambiguous response. The Client read model has no credential status or overlap deadline, and the contract does not define that recovery procedure. A changed resource version can reflect unrelated edits. | Define the non-secret credential status and the authorized recovery action after a lost one-time response. Keep plaintext out of reads and replay state, and specify how recovery interacts with the existing overlap window. | Resolved (reviewer) |

> R-01 Reviewer note: C02 links validation to C06, which checks tenant-configured and discovered endpoints at fetch time. It validates the resolved address and TLS hostname, rejects redirects, and limits self-hosted private access to explicit operator approvals. C07 applies the same policy to client JWKS retrieval.

> R-02 Reviewer note: C11 now surfaces partial rejection counts and prohibits retrying the partial-success request. Receiver deduplication and per-event reconciliation for partial rejections or ambiguous acknowledgements remain outside the documented v1 design. A stable event ID alone provides neither guarantee.

> R-03 Reviewer note: C02 correlates a lost response with its recorded operation ID. Authorized status reads expose non-secret credential metadata. Recovery requires a new operation ID and current resource version, revokes the lost current secret, preserves the predecessor's original deadline, and excludes plaintext from reads and replay state. C07 reflects these operations.

### Validation Tool Results

| Tool | Result | Interpretation |
|---|---|---|
| OpenAPI local reference and operation scan | PASS | The protocol, management, and probe documents contain 11, 20, and two paths respectively. All local component references resolve, operation IDs are unique, and secret recovery appears in the management API. |

### Summary

The revision closes the outbound-destination and credential-recovery findings. Tier 2 receiver deduplication and per-event reconciliation remain deferred.
