## Review

**Verdict:** NOT-READY
**Reviewer:** aidlc-architecture-reviewer-agent
**Date:** 2026-12-07T08:56:09Z
**Iteration:** 1
**Verdict Dictated:** no

### Findings

| ID | Severity | Location | Finding | Required action | Status |
|---|---|---|---|---|---|
| R-01 | Major | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/nfr-design/security-design.md > NFR1.3 and NFR1.4 | The design requires trusted resource request context and a validated principal type but leaves a C03 revision conditional. The current C03 request lists an optional proof and the response returns an opaque subject, scopes and an optional actor. The design explicitly denies unknown subject types for user-only operations and leaves the outcome for a known service principal unspecified. | Define and agree the C03 inputs for trusted request context and the validated principal returned across JWT, JWE and opaque tokens. Require denial of service and unknown principals on user-only operations. Verify API enforcement through the shared contract. | New |
| R-02 | Major | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/nfr-design/security-design.md > NFR1.3 | Atomic replay markers address races among application replicas. The Redis coordination boundary in NFR7.2 closes proof-dependent operations when Redis fails, but the design leaves proof acceptance after failover unspecified if the recovered store is reachable and has lost acknowledged markers. | Specify the continuity guarantee for replay state, or keep proof-dependent operations closed until affected proofs expire after a recovery that may have lost markers. Rehearse a failover within the proof acceptance window and verify prior accepted proofs are still rejected. | New |
| R-03 | Major | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/nfr-design/security-design.md > NFR1.2 and NFR1.5 | The design gives grant consumption and refresh rotation a transaction and requires C09 persistence before returning success. It leaves open whether C09 participates in that transaction. C09 returns an individual persistence outcome with no transaction context, so writing metadata before responding can still leave an incomplete committed rotation or exchange. The model also leaves the refresh family’s originating session linkage and its ordering with grant revocation unspecified. | Define the common commit boundary for consumption or rotation and C09 metadata, including how an unavailable C09 write affects the transition. Persist the originating session linkage and serialize issuance against grant and session revocation. Verify failed metadata writes and concurrent revocation against the committed state. | New |
| R-04 | Major | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/nfr-design/reliability-design.md > NFR3.3 | The restore procedure keeps affected token use closed until authoritative state returns or affected credentials are invalidated. C01 and C03 permit offline JWT validation through expiry using published keys. The restore procedure does not identify which validators observe the closure or how closure applies to an offline JWT that has already been issued. | Specify restore-time enforcement by credential type and validation boundary. Identify which operations can quarantine a tenant using authoritative state and state the intended handling of offline JWTs while keys remain published. Verify the result against the approved pre-revocation restore scenario. | New |
| R-05 | Major | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/nfr-design/security-design.md > NFR1.1 and NFR1.5 | Coarse tenant, client and endpoint throttles and durable grant consumption are specified, but the device transaction still has no shared polling state or persisted binding from approval to the authorized subject and session. Those are needed to enforce the polling rule across replicas and redeem the same approved identity after restart. | Define where approval retains the verified subject, session and authorization, and where per-device polling eligibility is updated. Verify that different replicas enforce the same polling state and redeem the same approved authorization once. | New |
| R-06 | Minor | aidlc/spaces/default/intents/261119-identity-server/construction/u3-oauth-and-token-policies/nfr-design/scalability-design.md > NFR3.2 | Scaling depends on sustained demand, CPU and queueing, with database pressure as a guardrail. No threshold, evaluation window or handoff defines when the service scales or when database contention suppresses scale-out. | Define initial scaling and database guardrail thresholds, or assign an infrastructure owner to set them from the approved load test before sizing is accepted. | New |

### Validation Tool Results

| Tool | Result | Interpretation |
|---|---|---|
| NFR Design traceability sensor | PASS. 23 detailed requirements and zero findings. | The traceability table covers every detailed requirement. The review findings concern how the mapped designs behave at their boundaries. |

### Summary

The design aligns with the approved .NET 11 baseline and adds a measurable peak-load gate, alert thresholds and C09 scope. Protected API validation, durable issuance, restore behavior, replay continuity and device polling still need concrete cross-component decisions.
