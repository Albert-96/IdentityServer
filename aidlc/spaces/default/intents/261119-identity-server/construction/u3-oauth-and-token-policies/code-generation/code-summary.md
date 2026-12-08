# U3 Code Summary

## Implementation

U3 extends the shared issuer with public SPA and mobile PKCE, tenant-bound service credentials and opt-in service exchange, device authorization, PAR, signed client assertions, discovery and UserInfo. Resource validation supports signed JWT, resource-key JWE and live opaque introspection. DPoP is enforced for opted-in clients and proof-required resources. Optional identity claims follow current persisted scope mappings. User grant writes and token responses share a tenant SQL transaction. Refresh rotation uses a single durable winner, 10-second grace, 14-day sliding expiry and a 90-day family cap.

Credential rotation and recovery bind the operation to the tenant and client with version checks and sanitized C10 events. Signing rotation publishes the staged key before activation and retains prior verification keys during overlap. Tenant migrations add device authorization, managed client credentials and resource proof policy.

## Verification

- U3 unit tests: 34 passed.
- U3 integration tests: 19 passed on local SQL Server and Redis with disposable fixtures.
- U1 and U2 unit regression runs: 41 and 44 passed. U1 and U2 integration regression runs: 15 and 26 passed at the earlier device/PAR milestone. The final integrated regression and packaging run belongs to Build and Test.
- Locked solution restore passed after adding U3 dependencies.

## Deferred verification and integration boundaries

Capacity benchmarks and infrastructure failover remain deferred per the local-only decision. The existing deployment hold applies. Privileged employee support exchange authorization remains assigned to U4. U3 general exchange accepts compatible same-client service sources and rejects employee and DPoP-bound sources. Resource JWE requires an explicitly configured public encryption certificate, and new managed client secret rotations require a configured positive overlap. The local suite covers stored email and preferred username, the authoritative optional identity values currently available. Production conformance and penetration testing remain release evidence.
