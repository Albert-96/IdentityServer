# U3 unit test instructions

## Setup and exact commands

Use the pinned .NET SDK and existing xUnit tooling. Create and register these projects before running the commands from the workspace root.

```powershell
dotnet test "tests/IdentityServer.U3.Tests/IdentityServer.U3.Tests.csproj"
dotnet test "tests/IdentityServer.U3.IntegrationTests/IdentityServer.U3.IntegrationTests.csproj"
```

## Expected coverage targets

Plan 5–8 cases per component for client and resource policy, protocol issuance and device state, storage and privacy, resource validation and signing or audit behavior. Cover positive, denied, expired, cross-tenant and concurrent outcomes. Use local integration tests for actual tenant stores, protocol endpoint boundaries and the device approval UI. The classic scope requires the existing suite to remain green.

## Fixtures and isolation

Use test-only SQL databases per run, a distinct test Redis namespace, local HTTPS issuer and reference clients, deterministic time and test-generated keys. Prove fixture target isolation before any write or cleanup. Stub external providers and audit delivery with controlled local fixtures. Run existing tests from Build and Test separately. Peak capacity and infrastructure failover are deferred.
