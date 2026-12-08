## Review

**Verdict:** NOT-READY
**Reviewer:** aidlc-architecture-reviewer-agent
**Date:** 2026-12-07T08:19:30Z
**Iteration:** 1
**Verdict Dictated:** no

### Findings

| ID | Severity | Location | Finding | Required action | Status |
|---|---|---|---|---|---|
| R-01 | Major | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/functional-design/functional-spec.md > Workflows 5–7 | Refresh advances a generation atomically, but the design leaves the commit boundary with C09 persistence unspecified. C09's `persistUserBoundRecords` reports the outcome for user-bound metadata without defining coordination with refresh advancement or one-time exchanges. A failed write can leave a consumed authorization or advanced family with no usable result, and the privacy projection has no documented guarantee of matching committed issuance. | Define which persisted grants, token records and refresh records each user flow writes through C09, when those writes commit relative to token issuance and consumption, and what clients observe if the store is denied or unavailable. Verify export and erasure of the resulting records by exact tenant and subject, including an independent tenant with matching identifiers. | New |
| R-02 | Major | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/functional-design/entities.md > RefreshFamily | The model records a grant and current generation, but no originating session or durable predecessor rotation time. The shared Authorization component and C05 require ending only families linked to the terminated session. Workflow 6 and BR3.3 also require a consistent 10-second decision across concurrent requests and replicas. | Define the durable link to the originating session and the committed generation metadata used to identify and time reuse. Put current grant and session checks on the refresh path and specify their ordering with concurrent revocation and rotation. Verify that an unrelated session and its refresh family stay active. | New |
| R-03 | Major | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/functional-design/rules.md > BR2.3 | The approved DPoP-first scope is recorded, but resource enforcement has an incomplete handoff. C03 accepts an optional proof without defining how the validator receives the trusted request context required to verify it. The design also leaves replay validation across replicas and the policy used to require proof at refresh and resource use unspecified. | Specify the trusted request context passed to C03, how issuance and resource validation use the same binding for each supported format, and how replicas reach one authoritative replay decision. Verify required-proof failure handling and that deferred mTLS is disabled in discovery and enforcement for this release. | New |
| R-04 | Major | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/functional-design/functional-spec.md > Workflows 2 and 5 | Workflow 2 delegates the service-versus-user permission decision to APIs, but C03 returns only an opaque subject and scopes, plus an optional actor. The design gives APIs no agreed way to obtain the validated subject kind consistently from signed, encrypted and opaque access tokens. | Define how the validation package conveys the validated subject kind or a documented typed principal to API authorization across all formats. Verify that service principals are rejected by user-only operations. | New |
| R-05 | Major | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/functional-design/functional-spec.md > Workflows 5 and 7 | FR16 and C01 provide an owned-token revocation endpoint. The design describes which records introspection should report as inactive after revocation, but has no workflow for accepting and committing a client's revocation request. | Add the revocation flow with tenant and client ownership checks, affected token and family state by token type, and the point at which authoritative introspection and C10 audit observe the committed outcome. | New |
| R-06 | Major | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/functional-design/entities.md > ProtocolTransaction | The device flow requires a durable approval that another request can redeem, but the transaction model has no field or relationship for the approving subject, session, or grant, and no durable polling state. The exchange therefore has no defined way to recover the approved identity and authorization or to honor polling limits across replicas. | Define persisted approval and polling data, including the verified user's authorization and its session linkage, the distinct verification and redemption references, and the atomic approval and consumption transitions. Verify polling and one-time redemption across replicas. | New |

### Validation Tool Results

| Tool | Result | Interpretation |
|---|---|---|
| Functional Design traceability sensor | PASS. 17 mapped inputs and zero findings. | The mapping resolves to declared business rules. The review findings concern the behavior and persistence those rules specify. |

### Summary

The DPoP-first release decision and use of the shared Authorization store are recorded. The design still needs explicit boundaries for committing token changes, validating issued principals and sender proofs, and completing revocation and device approval across replicas.
