# U5 unit test instructions

## Setup and exact commands

Bootstrap the projects under the shared pinned .NET SDK with existing test packages and lock files. Use a disposable catalog, independently addressable pooled and dedicated SQL targets, isolated Redis state and a synthetic authenticated OTLP receiver. Run from the repository root.

```powershell
dotnet test "tests/IdentityServer.U5.Tests/IdentityServer.U5.Tests.csproj"
dotnet test "tests/IdentityServer.U5.IntegrationTests/IdentityServer.U5.IntegrationTests.csproj"
```

## Coverage and isolation

Use 5–8 cases per component and integration verification for migration, pruning and telemetry. Exercise successful and interrupted migration, stale tenant admission, audit dependency outages, delivery reconciliation, retention configuration, trace correlation and secret redaction. Verify fixture isolation before writing or cleanup. Use synthetic payloads and local test secrets. Preserve previous unit suites and reserve receiving storage enforcement for production qualification.
