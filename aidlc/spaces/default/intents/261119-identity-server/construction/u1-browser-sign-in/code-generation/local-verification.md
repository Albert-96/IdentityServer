# Local browser sign-in verification

## Workstation

Use .NET SDK 11.0.100, Node.js 24.18.0, npm, a trusted localhost HTTPS development certificate, and local SQL Server and Redis. Install the UI and browser test dependencies from the workspace root.

```powershell
npm.cmd --prefix src/IdentityServer.Ui ci
dotnet restore IdentityServer.slnx --locked-mode
dotnet build IdentityServer.slnx --no-restore -m:1
pwsh -File tests/IdentityServer.U1.BrowserTests/bin/Debug/net11.0/playwright.ps1 install chromium
```

Supply local connection strings using the current shell environment. The fixtures replace the database names with unique disposable catalog and pooled test database names, apply the compiled migrations there, and remove those databases when the tests finish. Use a local principal that can create and remove those disposable databases.

```powershell
$env:IDENTITYSERVER_CATALOG_TEST_CONNECTION = 'Server=localhost;Database=IdentityServer_U1_Test_Catalog;Integrated Security=true;Encrypt=true;TrustServerCertificate=true'
$env:IDENTITYSERVER_POOLED_TEST_CONNECTION = 'Server=localhost;Database=IdentityServer_U1_Test_Pooled;Integrated Security=true;Encrypt=true;TrustServerCertificate=true'
$env:IDENTITYSERVER_REDIS_TEST_ENDPOINT = '127.0.0.1:6379'
pwsh -File tools/Test-U1.ps1
```

The browser fixture starts the issuer, sample client, and sample API on three available localhost HTTPS ports. It generates a signing certificate, an encryption certificate and a protected key ring for that run. The issuer hosts the Angular bundle. The fixture registers a confidential client before starting the sample hosts, then supplies its secret only to the sample server process.

The fixture covers authorization code and PKCE, the exact registered callback, a successful sample API call, tenant mismatch denial and rejection of the wrong PKCE verifier. The test database and Redis keys are isolated by run.

## Verified on this workstation

| Check | Result |
|---|---|
| .NET solution and Angular production bundle | Built successfully. |
| .NET unit tests | 41 passed. |
| Angular unit tests | 5 passed. |
| Local integration tests | 15 passed against disposable SQL Server databases, local Redis, live HTTPS issuer instances, and a local OTLP test collector. |
| Playwright browser tests | 4 passed through the live issuer, sample client and sample API. |

The integration checks include code replay rejection, tenant-scoped storage, audit payload redaction, and session and throttle sharing across two issuer processes. The recorded NFR performance targets were not measured at the approved peak workload. The existing Playwright example that calls an external website is outside this local verification.

## Image recipe

The root Dockerfile builds the Angular files and publishes only the Identity Server host and its production dependencies. Tests, sample hosts, local PFX files and local environment files stay outside the image. The runtime expects an HTTPS Kestrel certificate, protected signing and encryption certificates, a shared key directory, and environment-specific SQL Server and Redis settings. Docker was unavailable on this workstation, so the image recipe has no local build result. Deployment remains on hold.
