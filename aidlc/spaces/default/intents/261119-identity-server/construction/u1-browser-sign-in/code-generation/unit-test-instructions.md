# Browser Sign-in Tests · U1

## Setup

After plan approval, create the U1 xUnit projects, Angular test configuration, and Playwright browser fixture. Exercise application commands and queries in unit tests. Use real tenant-routed SQL Server and Redis for integration tests that verify tenant isolation, atomic code redemption and shared session state. Start Identity Server, the sample client, and the sample API on distinct documented HTTPS origins. Use the same issuer origin and shared test keys and state for replica integration. Load dedicated test secrets from protected local configuration.

The workstation has verified .NET SDK 11.0.100, Node.js 24.18.0, npm 11.3.0, SQL Server connectivity at `localhost` using Windows authentication, Redis connectivity at `127.0.0.1:6379`, trusted localhost HTTPS, and the project's npm Playwright browser binaries. Apply migrations to disposable catalog and pooled test databases. Use an isolated Redis test namespace. The workstation SQL connectivity check used `master`. Verify compatible binaries for the pinned .NET Playwright package after restoring the browser test project. The commands below are planned entry points after scaffolding and fixture setup. Report blocked checks separately from passed tests.

## Exact unit-scoped commands

Run from the repository root. Bootstrap the projects and the Angular test script before the first planned layer test.

```powershell
dotnet test "tests/IdentityServer.U1.Tests/IdentityServer.U1.Tests.csproj"
npm --prefix "src/IdentityServer.Ui" run test:u1
dotnet test "tests/IdentityServer.U1.IntegrationTests/IdentityServer.U1.IntegrationTests.csproj"
dotnet test "tests/IdentityServer.U1.BrowserTests/IdentityServer.U1.BrowserTests.csproj"
```

The U1 UI script selects the U1 spec paths only. The browser project uses a compatible browser installed through its pinned Playwright package. Propose the actual combined checkpoint command once the implementation and the required environment are available. Its approval is separate.

## Unit test scope

| Component and test file area | Count | Coverage |
|---|---:|---|
| Tenant · `TenantDiscoveryTests.cs` | 6 | Valid hint, unique domain, ambiguous domain, unknown code, disabled tenant, and catalog failure. |
| Identity · `TenantIdentityTests.cs` | 5 | Active credentials, invalid secret, disabled user, wrong-tenant membership, and neutral denial. |
| AdminPermissions · `RegistrationPermissionTests.cs` | 5 | Allowed admin, missing operation permission, another tenant, absent session, and scoped result visibility. |
| ClientRegistry · `ClientRegistrationTests.cs` | 6 | Valid registration, tenant-qualified client lookup, duplicate registration, invalid sign-in URI, invalid post-logout URI, and disallowed scope or grant. |
| Authorization · `BrowserAuthorizationTests.cs` | 8 | Request continuity, explicit tenant consent settings, PKCE, short expiry, stored session and subject binding, concurrent redemption, exact callback, and scoped privacy contract selection. |
| ApiValidation · `SampleResourceValidationTests.cs` | 6 | Valid signed access, wrong tenant, wrong audience, missing scope, expiry, and ID-token rejection. |
| Audit · `AuditEventTests.cs` | 5 | Successful login, unknown identity, registration fields, redaction, and surfaced delivery failure. |
| Angular UI · `browser-sign-in.u1.spec.ts` | 5 | Accessible labels, organization code prompt, submit pending, validation focus, and neutral denial with secret input cleared. |

## Integration and browser verification

- In SQL Server, verify schema installation, tenant-qualified identity and registration, scoped data export/erasure and duplicate or concurrent writes. Seed at least two tenants with matching local resource identifiers.
- Across two app instances, verify shared Redis session and throttle state and safe denial when required verification state is unavailable. Include issuer-side form protection and server-side authorization context checks.
- Verify the stable event schema and safe payloads against a test collector. Use synthetic users, client IDs, and credentials. Capture test data in disposable stores and isolate by run.
- Run four browser checks for authorized test client registration, real sign-in and expected-tenant API access, mismatched-tenant denial using the same token, and failed token issuance with an invalid verifier. Assert test IDs and user-visible behavior through PrimeNG v21 controls.

Unit tests can use fake clocks, controlled provider boundaries, and synthetic events. Integration and browser tests use real application hosts and configured backing dependencies. Respect test-after ordering and run every planned test level before claiming the working slice. The classic scope adds no extra numeric line-coverage floor. Keep existing tests green and retain the standard component and integration obligations.
