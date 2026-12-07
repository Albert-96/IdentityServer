# U2 Code Summary

U2 extends the existing issuer with tenant-bound credential policies, organizational OIDC sign-in, invitation activation, TOTP and passkeys, account recovery and profile management, consent and session revocation, and verified privacy operations. Federated users set credentials with their external provider. The additive Accounts migration and credential-version readers support staged rollout before credential writes are enabled.

A recovery caller verifies the scoped proof first at `/api/u2/account/recovery/verify`, receives a protected status capability before the credential write, and can check the outcome via `/api/u2/account/recovery/status` without resending the password. Erasure replay evidence is held independently of expired receipt metadata. Restore admission requires a verified checkpoint and complete reconciliation; missing evidence keeps restored data isolated. Export-file and erasure-receipt retention use independently approved deployment settings.

See [source manifest](source-manifest.json) for the exact paths, [traceability](traceability.json) for coverage, and [unit instructions](unit-test-instructions.md) for test entry points.

| Verification | Result |
| --- | --- |
| Locked .NET restore, .NET build and Angular production bundle | Passed, no .NET warnings or errors |
| U2 local unit, SQL/Redis integration, browser and Angular verification | 44 unit, 26 integration, 4 browser, 5 Angular passed |
| U1 local regression | 41 unit, 15 integration, 4 browser, 5 Angular passed |

The controlled federation fixture relays the exact private fixture login origin with CA and hostname verification. The issuer performs its discovery, token exchange and key retrieval over HTTPS. Restore checks use disposable SQL stores and verified replay inputs. Production IdP and SMS delivery, physical restore rehearsal, expected-peak performance, conformance, and a full manual accessibility audit were not exercised. Locked Angular dependency installation reported existing advisories.

## Erasure admission and restore repair

Live erasure checks the initialized, independently recoverable tenant ledger and validates the exact request and cutoff binding before destructive work. A missing or corrupt ledger leaves Identity and Authorization unchanged. Trusted operators can initialize a newly approved tenant from the primary environment using `dotnet <published-host>/IdentityServer.Host.dll --initialize-erasure-ledger=<tenant-guid>` with the approved configuration and shared key ring.

Restore replay now runs the same tenant- and subject-scoped C09 deletion path under the pinned approved policy and original cutoff. It removes eligible authorization records, preserves records the policy retains, and keeps other tenants untouched. A restore that needs older ledger entries without a cutoff remains isolated. Loss of the independent recovery volume requires recovery of authenticated ledger evidence and keys from trusted storage. Credential recovery evidence, uncertain message delivery and cleanup backlogs remain recorded separately in the prior review.

Before either store changes, erasure reserves durable replay capacity in the authenticated tenant ledger under its exclusive lock. A retry uses the original request binding and cutoff. Completion fills the reserved space. A pending reservation keeps restore admission closed. The reader preserves older completed entries, while older binaries fail closed on the new format. Deploy compatible readers and writers together. The local integration suite covers the single-slot race, interruption and restart, tenant binding, and older entries.

The initial combined run hit an intermittent browser failure in email confirmation. The isolated journey and the full combined rerun both passed.

## Restart recovery repair

Erasure first records a SQL claim, then reserves ledger capacity before any destructive work. The worker resumes expired claims and reconciles earlier Verified jobs only when the existing reservation matches the tenant, request, subject, approved policy and cutoff. In a restored environment, trusted maintenance can finish matching pending erasures while ordinary tenant access remains closed. The trusted restore workflow must refresh the admission evidence and marker before reopening access. Restart integration tests cover all three paths and isolation when evidence is inconsistent.
