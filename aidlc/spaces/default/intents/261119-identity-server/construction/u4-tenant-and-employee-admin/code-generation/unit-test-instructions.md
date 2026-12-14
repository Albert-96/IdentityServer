# U4 unit test instructions

## Setup and exact commands

Bootstrap the projects with the pinned .NET SDK, xUnit and Playwright. Use isolated SQL databases for catalog, pooled and dedicated storage and a per-run Redis namespace. Build the existing Angular UI before browser tests. Execute these from the repository root after bootstrap.

```powershell
dotnet test "tests/IdentityServer.U4.Tests/IdentityServer.U4.Tests.csproj"
dotnet test "tests/IdentityServer.U4.IntegrationTests/IdentityServer.U4.IntegrationTests.csproj"
dotnet test "tests/IdentityServer.U4.BrowserTests/IdentityServer.U4.BrowserTests.csproj"
```

## Expected coverage

Plan 5–8 cases per component and boundary integration tests for platform and tenant authorization, bootstrap, provisioning, move and restart, delegated support, account/provider management and audit recovery. Test denial, interrupted writes, and scope separation. Preserve the existing suite. Reserve representative workload and multi-zone checks for an environment that supports them.

## Isolation

Use generated tenant, employee, grant and operation identifiers. Verify all fixture targets are disposable before writes and cleanup. Run two independent local processes for stale admission and restart checks with separately addressable pooled and dedicated stores. Use a deterministic test clock and local IdP and collector fixtures.
