# U2 Code Generation Plan — Sign-in and Account Management

## Summary

- Builds: Make pending erasures recoverable after interruption while preserving the restored tenant access boundary.
- Touches: The existing privacy coordinator, job store, maintenance worker, restore admission and integration tests.
- Tests: Exercise interruption around the SQL claim and reservation, trusted recovery with tenant access closed, and the complete U1 and U2 suites.

## Scope and plan decisions

Extend the existing issuer, tenant storage and Redis session path. Keep public self-registration deferred. U4 owns admin portal surfaces, U3 owns opaque introspection, U5 owns environment migration and restore execution, and U6 owns release certification. Keep the deployment hold. Use the pinned repository package graph and approved runtime. Verify platform support for the needed passkey and dynamic federation integrations against the pinned packages before wiring them. Any added dependency must be justified and pinned in the existing dependency files.

Address the functional, non-functional and infrastructure review findings in the implementation and tests. The U2 account UI owns the proposed status sub-contract in Step 9. The C05 completion path keeps its existing tenant/subject authorization and proof requirements. Restore remains isolated unless authoritative credential and erasure evidence can be verified.

## Ordered implementation

- [x] Step 1 — Map the existing issuer and configuration entry points, record the source baseline with the scoped manifest rules, and establish the U1 test baseline using the saved verification command and disposable environment. Record unavailable dependencies separately. Create minimal U2 module registration under the existing shared issuer and document candidate configuration and features. Confirm app services and tests can use the existing locked restore and Angular build. **Trace:** US2.2, US2.4, US2.5 and NFR7.1.
- [x] Step 2 — Bootstrap the xUnit unit, SQL/Redis integration and Playwright browser projects named in the test instructions, register them in `IdentityServer.slnx`, and add the U2 Angular test entry using the existing Angular runner. Scope `test:u1` to the original U1 spec so it keeps selecting the same tests when U2 specs are present. Reuse fixture helpers through source links or shared test-only code, and keep all fixtures out of the production image. Verify project discovery and Angular test selection before the first layer test. **Trace:** US2.5 and NFR7.1.
- [x] Step 3 — Implement the data model and additive tenant EF migration in `IdentityServer.Domain` and `IdentityServer.Infrastructure/Persistence`. Name the schema and state changes as follows. **Trace:** US2.2–US2.4, US3.1, US3.3–US3.5, FR27, BR1.1–BR5.1 and NFR3.4/NFR6.1–NFR6.2.
  - Extend `TenantUser` with `CredentialVersion`, `LockoutUntil`, `FailedCredentialAttempts`, invited status and support for an absent local `CredentialReference` on a federated account. Scope normalized email uniqueness to the tenant. Existing users and identifiable legacy sessions start at version zero where safe. Leave the prior database data readable across the additive migration.
  - Introduce tenant `Invitation` with `InvitationId`, `InviteeEmail`, `PendingUserId`, `RedeemedUserId`, `Status`, `ExpiresAt` and `ProofVerifier`. Add `TenantIdentityProvider` with `ProviderId`, `Authority`, `ClientId`, `SecretReference`, `ClaimMapping`, `Status` and `Revision`. Add `UserLogin` with `LoginId`, `UserId`, `ProviderId`, `ValidatedIssuer` and `ExternalSubject`. Each record carries `TenantId` and uses tenant-qualified identity and ownership constraints.
  - Add `Authenticator` with `AuthenticatorId`, `UserId`, `Method`, `Status`, `ProtectedMaterial` and method-specific `LastAcceptedStep`, credential ID and public key or protected verifier. Add `AccountProof` with `UserId`, `OperationId`, `Purpose`, `DestinationBinding`, `ProofVerifier`, `ExpiresAt` and `Status`, scoped by `TenantId`.
  - Extend `SharedSession` with `AuthenticatedAt`, `Assurance`, `IdleExpiresAt`, `AbsoluteExpiresAt` and `CredentialVersion`. Bind the existing `TenantGrant` to the tenant client and scope set and use its existing status as consent authority. Persist session and credential-version links on durable refresh authorization when present, using `SessionId` and `CredentialVersion`; leave wider refresh lifecycle and opaque introspection to U3.
  - Add tenant `RecoveryOperation` with `OperationId`, `UserId`, `StatusVerifier`, `CredentialVersionCutoff`, `Status`, `ExpiresAt`, and `LeaseUntil`. Add `PrivacyRequest` with `RequestId`, `SubjectId`, `Operation`, `Status`, `PolicyRevision`, `VerifiedAt`, `StoreProgress`, `CompletedAt` and `LeaseUntil`. Add scoped `PrivacyArtifact` with `ArtifactId`, `RequestId`, `Kind`, `PrivateStorageReference`, `PublishedAt`, `ExpiresAt`, and `DeletionStatus`. Add minimal `ErasureReplayEntry` in the independent recovery store with `RequestId`, `TenantId`, `ProtectedSubjectReference`, `PolicyRevision`, `CompletionSequence` and `CommittedAt` to support gap-free restore checks. Use a protected recovery checkpoint containing `TenantId`, `BackupCheckpoint`, `ErasureWatermark` and `CredentialWatermark`. Require a fresh account recovery where authoritative credential changes cannot be safely recovered. Apply least-privilege storage access. Use unique keys and expiry/claim indexes to enforce transitions without duplicate work.
- [x] Step 4 — Write and run `TenantAccountSchemaTests.cs` after the migration layer. Verify populated U1 upgrades, tenant-qualified keys, invite/user collisions, safe legacy credential-version baselines, atomic proof updates and invalidation of ambiguous legacy state. Verify the migration is additive for compatible readers. **Trace:** US2.2, US3.1, US3.3, NFR3.4 and NFR9.1.
- [x] Step 5 — Implement tenant-scoped repositories and protected storage adapters. Extend `TenantAccounts.cs`, `TenantDbContext.cs`, `TenantFrameworkStores.cs`, `AuthorizationSubjectData.cs` and `RedisAuthorizationState.cs` through existing abstractions. Add focused U2 repositories for invitation, factors, links, recovery and privacy. Support conditional writes, version checks, bounded paging, leased worker operations, and durable exact-once logical effects. Use the same Authorization Grant for consent and revocation. Enforce expiry at the read boundary and preserve deletion progress across interrupted object and metadata operations. **Trace:** US2.2–US2.4, US3.1, US3.3–US3.5, NFR1.3, NFR3.4 and NFR6.1.
- [x] Step 6 — Write and run `AccountStoreTests.cs` and `PrivacyStorageTests.cs` after the repository layer. Use disposable SQL/Redis and a controllable private storage fixture. Verify concurrent writes, repeat operations, shared grant reads, independent expiry, tenant-scoped pagination, partial publish and deletion, and export denial at expiry. **Trace:** US3.1, US3.3–US3.5, NFR3.2 and NFR6.1–NFR6.2.
- [x] Step 7 — Implement application policies in the existing Identity, Authorization and Audit modules. Add local password policy and shared lockout, TOTP, one-time recovery codes, enrolled passkeys, session freshness and assurance, invitation-only activation, dynamic approved provider sign-in and explicit account linking. Keep external credential setup with the external IdP. Separate local setup, active-account linking and credentialless/disabled account handling. Add tenant-bound profile changes and both-address email verification, replaceable messaging, consent and session revocation, and verified export and erasure. Persist recovery result and revocation with the credential change and reject earlier credential versions across replicas. Pin each privacy request to a verified policy revision. Publish completion only after the required stores and independently recoverable erasure evidence agree. Emit allow-listed C10 events with stable identities. **Trace:** US2.2–US2.5, US3.1, US3.3–US3.5, US5.5.
- [x] Step 8 — Write and run `LocalCredentialTests.cs`, `AuthenticatorAndAssuranceTests.cs`, `FederationAndInvitationTests.cs`, `AccountRecoveryTests.cs`, `ConsentAndSessionTests.cs`, `PrivacyPolicyAndLifecycleTests.cs`, and `AccountAuditTests.cs` after business logic. Check 5–8 behaviors per component area and its failure boundaries using fake clocks and controlled adapters. **Trace:** All U2 stories in Step 7 and NFR1, NFR5, NFR6 and NFR7.
- [x] Step 9 — Wire browser account and protocol behavior in the existing Host. Extend the current sign-in controller and pipeline where shared authentication requires it, and add U2 modules for the account, invite, federation, privacy and consent surfaces. Define the U2 reset-status sub-contract before building it. Issue a protected, expiring, tenant- and attempt-bound status capability upon verification of the recovery proof, before the password write. A retry with that capability reads an allowed pending or complete state through the dedicated status path, does not present another password, and receives a neutral result when invalid or out of scope. Keep the capability out of URLs and diagnostics. Preserve tenant selection, CSRF protection, exact callback and U1 authorization behavior. Expose U4-facing account and provider operations only through their approved scoped service interfaces. **Trace:** US2.2–US2.5, US3.1, US3.3–US3.5 and NFR1.1/NFR3.4.
- [x] Step 10 — Write and run `AccountIssuerIntegrationTests.cs`, `PrivacyAndRestoreTests.cs`, and `CredentialRolloutTests.cs` after endpoints and their dependencies. Verify a lost reset response on one replica followed by status on another; exactly one password write; denied old sessions; grant revocation; and verified policy/configuration boundaries. Rehearse restoring a backup before a committed reset or erasure. Verify checkpoint consistency, gap-free independently recoverable replay before admission and safe rejection when a backup is ineligible because required evidence expired. For any unrecoverable credential changes, stop affected account access, invalidate its prior sessions and refresh state, and require fresh recovery under an authorized restore procedure. **Trace:** US3.3–US3.5, US6.2 integration dependency and NFR1.3/NFR3.3–NFR3.5/NFR6.2/NFR9.1.
- [x] Step 11 — Extend the Angular account experience with accessible tenant-aware invite and external sign-in, passkey/MFA, recovery, profile, consent and grant/session controls. Retain the established entry points and style. Use existing Angular and PrimeNG components and add `data-testid` attributes to interactive elements. Preserve safe user input across retry and clear credentials and one-time codes according to the design. Privacy operations remain on their authorized surface. **Trace:** US2.3–US2.5 and US3.1/US3.3–US3.5, NFR8.1.
- [x] Step 12 — Write and run `browser-accounts.u2.spec.ts` and U2 Playwright `AccountJourneyTests.cs`. Verify local and federated invitation, MFA or passkey transitions, two-address confirmation, consent and revocation, neutral states, and keyboard, focus and screen-reader interaction. Exercise the shared issuer, SQL/Redis fixtures, controlled OIDC provider, and verified tenant separation. **Trace:** US2.3–US2.5, US3.1/US3.3–US3.5 and NFR8.1.
- [x] Step 13 — Materialize test setup and environment-bound configuration. Expose both privacy durations independently and require validated approved settings and policy binding before enabling production privacy operations. Use a restore admission marker, checked against the authoritative erasure and credential records, for any recovered environment. Stage expansion, reader enforcement and writer enablement; after any version advance, hold rollback targets to compatible readers. Configure sanitized dependency and cleanup metrics. Preserve the existing shared image and separate migration ownership, with release promotion held. Run the exact U2 commands and the established U1 verification. **Trace:** US5.5 and NFR2–NFR7/NFR9.
- [x] Step 14 — Record implementation, verification evidence and unverified environment/release checks in the code summary. Document the proposed U2 account-status contract and restore prerequisites there, and register source paths and traceability using the Code Generation artifact contract. Include distinct traceability dispositions for U3 introspection, U4 portal and U5/U6 restore migration and release rehearsal. **Trace:** U2 acceptance criteria and NFR7.1/NFR9.1/NFR10.1.

## Rework scope

- [x] Step 15 — Fix erasure admission and resumption. Verify the tenant's independently recoverable, initialized ledger before any Identity or Authorization erasure mutation. Wire the trusted provisioning or operational initialization path and refuse work when ledger readiness or approved policy cannot be established. Preserve tenant and request binding. Write and run cases for missing or unusable ledger with unchanged Identity and Authorization records, recovery after provisioning, and idempotent resume. **Trace:** FR14, AC3.5.1, NFR6.1–NFR6.2.
- [x] Step 16 — Replay completed erasures before restore admission. Use the same tenant- and subject-scoped C09 deletion and retention rules as live erasure, using the pinned approved policy. Revocation alone cannot settle replay. Leave restore isolated if the policy or replay evidence cannot be verified. Write and run a pre-erasure restore case with eligible Authorization records, policy-retained records and matching records from another tenant. Verify repeat replay is safe. **Trace:** FR14, AC3.5.1, NFR3.3, NFR6.2 and NFR9.1.
- [x] Step 17 — Run complete local U2 verification and the U1 regression, capture evidence, update manifest and traceability, and open an independent review of the fixes. Propose the checkpoint command that runs U1 and U2 in order and fails on either nonzero exit. Use disposable test stores. **Trace:** NFR7.1 and the U2 checkpoint decision.

## Ledger capacity repair

- [x] Step 18 — Persist a tenant-scoped erasure reservation atomically under the ledger's exclusive lock before either store mutates. Bind it to the request, protected subject, approved policy revision and original cutoff. Charge the reservation for the completed entry and its metadata within the existing capacity limit. Retry the same request against its original reservation, finalize without competing for capacity again, and preserve earlier ledger entries. Withhold restore admission when outstanding reservations intersect the restore window unless their effects can be reconciled using verified evidence. **Trace:** FR14, AC3.5.1, NFR6.2, U2 review finding R-01.
- [x] Step 19 — Verify two different requests with ledger space for one. Assert only the reserved request can mutate either store, the other leaves both stores intact, and the winner can finalize after an interrupted attempt without reserving extra space. Verify exact tenant binding and restore behavior while a reservation is pending. Then run the approved combined checkpoint suites, update artifact evidence and obtain independent review. **Trace:** AC3.5.1, NFR3.5, NFR6.2 and NFR7.1.

## Restart recovery repair

- [x] Step 20 — Claim the authorized erasure durably in SQL before reserving ledger space. Keep the claim resumable after lease expiry and reserve capacity before any destructive store work. Handle already reserved requests still in Verified state by reconciling the existing durable reservation with its exact tenant, request, subject, cutoff and approved policy. Reuse the reservation and preserve existing bindings, capacity limits and idempotency. **Trace:** FR14, AC3.5.1, NFR3.5, NFR6.2 and review-03 R-01.
- [x] Step 21 — Let trusted maintenance reconcile a pending erasure for a restored tenant while ordinary tenant admission stays closed. Scope maintenance to known, authorized erased subjects and pending requests with verified restore evidence and policy. Reconcile stale admission evidence through the trusted restore workflow before opening ordinary access. Deny recovery through this path if tenant binding, restore evidence, ledger or policy is invalid. **Trace:** FR14, AC3.5.1, NFR3.3, NFR6.2, NFR9.1 and review-03 R-02.
- [x] Step 22 — Test both interruption boundaries, including restart after SQL claim and before a reservation, restart after allocation with a Verified job from earlier code, and restart during erasure for an already admitted restored tenant. Verify maintenance can complete trusted work while ordinary access is denied, then verify readmission after reconciliation. Check inconsistent evidence, replay, and tenant isolation. Run the combined U1 and U2 suites, update implementation evidence, and obtain independent review. **Trace:** AC3.5.1, NFR3.5, NFR6.2 and NFR7.1.

## Assumptions

- Step 18 adds one protected reservation record to the existing ledger. It holds request ID, tenant, protected subject reference, policy revision, original cutoff, reservation state and reserved capacity. This makes the reservation survive process interruption and binds its space to the eventual replay record.

## Sources

- [U2 functional design](../functional-design/functional-spec.md), [account activation decision](../functional-design/functional-design-questions.md) and [functional review](../functional-design/reviews/review-01.md)
- [NFR requirements](../nfr-requirements/security-requirements.md), [retention decision](../nfr-requirements/nfr-requirements-questions.md), [NFR design](../nfr-design/security-design.md) and [NFR design review](../nfr-design/reviews/review-01.md)
- [Infrastructure design](../infrastructure-design/infrastructure-specification.md), [verification design](../infrastructure-design/cicd-pipeline.md) and [infrastructure review](../infrastructure-design/reviews/review-01.md)
- [Assigned stories](../../../inception/units-generation/unit-of-work-story-map.md) and [shared contracts](../../../inception/contract-design/contract-summary.md)

## Testing Contract

```json
{
  "version": 1,
  "methodology": "test-after",
  "source": "team",
  "ordering": "Implement each applicable testable layer, then write and run that layer's tests.",
  "scope": "classic",
  "test_strategy": "standard",
  "project_type": "greenfield",
  "applicable_notes": [
    {
      "layer": "org",
      "text": "We treat tests as a first-class deliverable in every Bolt. The specific\nmethodology (TDD, BDD, ATDD, or classic test-after) is affirmed at\npractices-discovery and recorded in `team.md` under this heading with explicit\n`Methodology` and `Ordering` fields; Code Generation resolves those fields\nindependently from coverage, tooling, and scope notes.\n\nWhen no posture has been affirmed, our default per scope is:\n- **Methodology**: test-after\n- **Ordering**: implement each applicable testable layer, then write and run\n  that layer's tests.\n- `mvp`, `enterprise`, `feature`, `infra` add an 80% line-coverage\n  floor and CI execution before merge.\n- `bugfix`, `security-patch` add a targeted regression for the specific\n  bug/vulnerability and require the existing suite to remain green.\n- `express` uses the Minimal strategy: requirement-driven unit tests (one per\n  requirement, with a happy-path floor per component); existing tests remain\n  green.\n- `poc`, `refactor`, `workshop`, `classic` add no extra new-test floor and require the\n  existing suite to remain green.\n\nThe active `Test Strategy` still applies in every scope and determines test\nvolume/types. Scope floors are additive; they never reduce or replace the\nselected strategy.\n\nBuild and Test verifies defined coverage floors and affirmed quality targets;\nthey may not be weakened to make a step pass.\n\nAffirm a stricter posture in `team.md` if the team commits to one."
    },
    {
      "layer": "team",
      "text": "- **Methodology**: test-after\n- **Ordering**: Implement each applicable testable layer, then write and run that layer's tests.\n- **Methodology evidence**: The team selected test-after per layer during the interview.\n- The PRD calls for unit and integration tests for every flow, OpenID conformance before launch, and dependency and container scanning in CI."
    }
  ],
  "obligations": {
    "strategy": "standard",
    "strategy_volume": [
      "Five to eight tests per component.",
      "Unit tests plus integration tests for key boundaries.",
      "Add E2E, performance, or security tests when requirements demand them."
    ],
    "scope_floor": [
      "Keep the existing test suite green.",
      "This scope adds no extra new-test floor beyond the selected test strategy."
    ],
    "combination_rule": "Apply every selected-strategy obligation and every scope-floor obligation; neither replaces the other, and a targeted scope regression may add the narrowest necessary test type beyond the strategy default."
  },
  "plan_profile": {
    "methodology": "test-after",
    "runner_step": "Bootstrap the minimal test runner/configuration and record the exact unit-scoped command.",
    "runner_ready_before_first_test": true,
    "testable_layers": [
      "Data model / database behavior",
      "Repository / data access",
      "Business logic",
      "API / endpoint",
      "Frontend behavior"
    ],
    "steps": [
      "Project structure and production configuration skeleton.",
      "Bootstrap the minimal test runner/configuration and record the exact unit-scoped command.",
      "Data model / database behavior - implement.",
      "Data model / database behavior - write and run its tests after implementation.",
      "Repository / data access - implement.",
      "Repository / data access - write and run its tests after implementation.",
      "Business logic - implement.",
      "Business logic - write and run its tests after implementation.",
      "API / endpoint - implement.",
      "API / endpoint - write and run its tests after implementation.",
      "Frontend behavior - implement.",
      "Frontend behavior - write and run its tests after implementation.",
      "Environment/build configuration.",
      "Documentation and traceability."
    ]
  },
  "input_sha256": "sha256:f15dea6ee6bf7eafeed6afcd9623a807f39b9e448726b2671ca506cfe4e6c5d3",
  "contract_sha256": "sha256:0fd65cc09f610317b8b05055ae06e036fdd65141b6f2c8d97d49531f0a57893f"
}
```
