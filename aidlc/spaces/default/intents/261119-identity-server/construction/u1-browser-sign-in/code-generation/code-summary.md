# Code Generation Summary · Browser Sign-in U1

## Implementation

- `src/` contains the .NET 11 Domain, Application, Infrastructure and ASP.NET Core Host projects plus the Angular and PrimeNG UI. One issuer process serves the UI and protocol endpoints. Business rules depend on application contracts. Tenant-aware SQL Server and Redis implementations are wired in the host.
- The registration command and tenant and client queries share the tenant-routed SQL Server databases. The catalog and tenant migrations are versioned separately. OpenIddict performs final code validation and atomic redemption. The issuer resolves tenant storage before OpenIddict accesses it.
- The Host uses MVC controllers for sign-in, client administration, protocol pass-through, and UI routes. `Program.cs` calls the Application, Infrastructure, and Host registration extensions and supplies the catalog connection setting. Tenant routing selects the scoped tenant database connection before tenant queries run. The structured audit sink writes the existing fields from an `AuditEvent`.
- `samples/` contains the local confidential web client and resource API. `tests/` contains the U1 test projects and localhost fixtures for SQL Server, Redis, HTTPS, the OTLP collector and Playwright.
- `tools/Test-U1.ps1` is the proposed integrated verification command. The application-only `Dockerfile` is a packaging recipe. See the [source manifest](source-manifest.json) for changed paths and [local verification](local-verification.md) for setup and commands.

## Local verification

| Check | Result |
|---|---|
| .NET solution and Angular bundle | Built successfully |
| .NET unit tests | 41 passed |
| Angular unit tests | 5 passed |
| SQL Server, Redis, issuer and OTLP integration tests | 15 passed |
| Playwright browser checks | 4 passed |

The browser suite exercised confidential client registration, sign-in and expected-tenant API access, wrong-tenant denial, and rejection of an invalid verifier. The integration suite also verified a real session and shared throttling across two localhost issuer instances. Individual suites ran locally. The combined checkpoint command awaits separate authorization.

## Remaining verification

- The application image was not built because no Docker CLI was available. No deployment was performed.
- Local checks establish behavior. Peak-load latency, scale, and recovery targets remain unmeasured. Production audit platform behavior and issuer key rotation overlap are covered by later Units.
- The pooled database uses scoped EF Core queries, tenant-qualified writes and SQL constraints. Database-level row security, dedicated database parity, and full WCAG validation remain broader verification work.
- The existing root Playwright example requires an external site and is outside the localhost runs. The repository uses nuget.org as its sole package source, and locked restore passed without NU1507.

## Sources

- [Approved code plan](code-generation-plan.md)
- [Unit test instructions](unit-test-instructions.md)
- [Traceability](traceability.json)
