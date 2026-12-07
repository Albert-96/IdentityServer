# U2 Test Instructions — Sign-in and Account Management

## Setup and exact U2-scoped commands

Use the repository's pinned .NET SDK, its existing xUnit/Playwright packages, and the existing Angular test runner and UI toolchain. Bootstrap the three U2 projects and the exact Angular include before executing the first new test. Use existing locked restore and analyzer settings. Run from the workspace root once the corresponding runner has been created.

```powershell
dotnet test "tests/IdentityServer.U2.Tests/IdentityServer.U2.Tests.csproj"
dotnet test "tests/IdentityServer.U2.IntegrationTests/IdentityServer.U2.IntegrationTests.csproj"
dotnet test "tests/IdentityServer.U2.BrowserTests/IdentityServer.U2.BrowserTests.csproj"
npm --prefix "src/IdentityServer.Ui" run test:u2
```

The U2 UI script invokes `ng test --watch=false --include=src/browser-accounts.u2.spec.ts`. Preserve selection of the original `browser-sign-in.u1.spec.ts` in the U1 script. The browser project uses the browser binaries installed through the pinned .NET Playwright package.

Use the existing test-only catalog and pooled SQL connection settings and Redis endpoint. Replace database and key namespaces with per-run disposable values. Allocate isolated test issuer and test-provider HTTPS origins, configurable clock, message sink, and protected export directory or storage fixture. Generate initial test identities and key material per run. Run no fixture operations against live tenant data or production providers.

## Coverage by component

For the restart recovery repair, verify both SQL-claim and reservation interruption boundaries. Start the recovery worker after interruption and prove that a restored tenant stays closed to ordinary requests while trusted maintenance finishes the authorized erasure. Verify fresh restore admission after successful reconciliation and fail-closed behavior for mismatched or missing evidence. Run the U2 integration suite and then the approved combined checkpoint command.

For the capacity repair, use an isolated protected ledger fixture with capacity for one completed entry. Run two distinct erasures concurrently and verify that the rejected request leaves both stores intact. Restart between reservation and completion to verify idempotent recovery. Run the U2 integration command and use the already approved combined checkpoint command for the full U1 and U2 suites.

For the erasure repair, extend the U2 integration tests to verify that an unavailable ledger leaves both stores untouched, that restore replay removes eligible authorization records while preserving records covered by policy, and that matching subjects in another tenant are untouched. Run the U2 integration command above and `pwsh -NoProfile -File tools/Test-U2.ps1` with the disposable connection settings. The combined checkpoint command is approved through AI-DLC separately.

| Unit test area | Planned cases | Coverage emphasis |
| --- | --- | --- |
| Local credentials | 5–8 | Valid login, lockout, lockout expiry, invalid credentials, denied membership and password policy |
| Authentication factors and assurance | 5–8 | TOTP, one-time recovery, passkey verification, tenant/client assurance, freshness and credentialless accounts |
| Federation and invitations | 5–8 | Direct invite, external-only invite, wrong tenant, expired proof, unrelated existing account and callback failure |
| Profile and recovery | 5–8 | Valid reset, neutral initiation, two-address confirmation, locking, current credential version and duplicate recovery status |
| Consent and sessions | 5–8 | Tenant client policy, scoped list, grant and session revocation, linked refresh and idle/absolute expiry |
| Privacy policies and request lifecycle | 5–8 | Exact export and receipt time boundaries, invalid configuration, pinned revision, minimized response and scoped retries |
| Audit | 5–8 | Allowed event types and outcome, redaction, unknown actor, correlation, stable identity and failed delivery status |

After each layer is implemented, write and run its named tests. Use real SQL and Redis for persistence, concurrency, replica continuity, lost-response checks and revocation. Use isolated OIDC and messaging fixtures for browser integration. Exercise backup/reconciliation in disposable stores and test with settings that have different short export-file and receipt durations. Test absence of required production settings separately from ordinary sign-in.

Classic adds no numeric line-coverage floor beyond the approved test strategy. Existing U1 tests must remain green. Run the existing U1 verification separately as a baseline and regression, using its recorded configuration. Report browser, production-provider, peak-load, conformance, and backup rehearsal evidence at the level actually exercised.
