## Review

**Verdict:** NOT-READY
**Reviewer:** aidlc-architecture-reviewer-agent
**Date:** 2026-12-10T03:50:54Z
**Iteration:** 1
**Verdict Dictated:** no

### Findings

| ID | Severity | Location | Finding | Required action | Status |
|---|---|---|---|---|---|
| R-01 | Major | src/IdentityServer.Infrastructure/Persistence/TenantMoveStore.cs > CopyAndCutOverAsync, src/IdentityServer.Infrastructure/Persistence/TenantDbContext.cs > ValidateTrackedTenants | The catalog application lock lives on a dedicated SQL connection. An admitted request may still hold a bound source context after that connection is lost and the catalog releases its lock. The move writes a closed fence, but ordinary data writes check tenant identity only and do not share a transaction with the fence. The existing drain test holds a healthy lock and does not establish that an already-admitted write is rejected after the old route closes. | Enforce the route generation and closed fence within the tenant write transaction, including set-based writes. Test losing the catalog lease while previously admitted tenant work still holds the old route, and verify that cutover cannot lose an acknowledged write. | New |
| R-02 | Major | src/IdentityServer.Host/U4/TenantUsersController.cs > CreateAsync, src/IdentityServer.Host/U4/TenantCatalogMutation.cs > CreateAsync | Account creation persists the invitation, then calls the invitation sender outside the transaction. A completed replay restores DeferredWork and calls the sender again. This can send an already accepted invitation twice, and a process that stops after commit but before delivery has no worker to resume delivery unless the caller retries before replay expiry. | Persist a single durable delivery operation with the invitation, claim it independently of API replays, and distinguish known delivery acceptance from ambiguous outcomes. Verify an accepted replay does not deliver again and a restart resumes unsent work. | New |
| R-03 | Major | src/IdentityServer.Host/U4/TenantCatalogMutation.cs > CreateAsync, src/IdentityServer.Infrastructure/Persistence/PrivacyStore.cs > erasure | Protected replay records include the created user response and deferred invitation message, but have no subject index and the erasure path does not remove them. Clearing email and display name from the account leaves a copy of these fields in the replay store until expiry and later scheduled cleanup, which is paused during maintenance. | Tie personal replay data to the subject and include it in verified erasure and retention handling, or persist a minimal replay result without identity details or reusable invitation material. Test that completed erasure removes affected replay data and preserves another tenant’s records. | New |
| R-04 | Major | src/IdentityServer.Infrastructure/Persistence/TenantMoveStore.cs > CopyAndCutOverAsync | The approved window is checked before copying. A slow copy or validation may run past the end and the same request will still open the target and switch the catalog route without another decision. The approved off-hours window therefore does not control terminal cutover. | Recheck the window and approved recovery decision before opening the target and committing the route switch. Preserve the verified closed state on overrun and exercise a test that advances the clock during copy. | New |
| R-05 | Minor | aidlc/spaces/default/intents/261119-identity-server/construction/u4-tenant-and-employee-admin/code-generation/source-manifest.json > writes | Two entries are nested AI-DLC machine-local session metadata under the Angular project, rather than application or test inputs. They should not enter the source review or a commit. | Exclude the nested runtime files from the source manifest and from version control. | New |

### Validation Tool Results

| Tool | Result | Interpretation |
|---|---|---|
| Code Generation traceability sensor | PASS, zero findings | All declared rows resolve. This does not demonstrate correct recovery or transactional behavior. |
| U4 xUnit unit suite | PASS, 12 of 12 | Independently reran the U4 unit suite. |
| U4 integration and browser suites | Independent launch reached test discovery but fixture-dependent tests stopped because the local SQL environment was unset | The orchestration run reports 10 integration and 4 browser passes with disposable fixtures. The independent run does not verify SQL-backed execution. |

### Summary

The current build covers core administration and move scenarios. Before release, verify old-route writes remain fenced after lease loss, enforce the agreed window at cutover, and make invitation delivery and erasure durable across API retries.
