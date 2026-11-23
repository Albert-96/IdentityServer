# Unit Dependencies

## Dependency graph

Each dependency identifies a unit whose code or verification inputs are required. U2 and U3 can be implemented and tested independently once U1 is available.

The `service` kind for U2, U3, and U4 describes work that extends the Identity Server executable established by U1. Those units share its deployment image. U5 provides the separate migration executable.

```yaml
units:
  - name: u1-browser-sign-in
    kind: service
    depends_on: []
  - name: u2-sign-in-and-accounts
    kind: service
    depends_on: [u1-browser-sign-in]
  - name: u3-oauth-and-token-policies
    kind: service
    depends_on: [u1-browser-sign-in]
  - name: u4-tenant-and-employee-admin
    kind: service
    depends_on: [u1-browser-sign-in, u2-sign-in-and-accounts, u3-oauth-and-token-policies]
  - name: u5-migration-and-observability
    kind: service
    depends_on: [u1-browser-sign-in, u2-sign-in-and-accounts, u3-oauth-and-token-policies, u4-tenant-and-employee-admin]
  - name: u6-packaging-and-release-verification
    kind: packaging
    depends_on: [u1-browser-sign-in, u2-sign-in-and-accounts, u3-oauth-and-token-policies, u4-tenant-and-employee-admin, u5-migration-and-observability]
```

| Unit | Direct dependencies | Integration |
|---|---|---|
| U1 | None | Issuer endpoints for sample clients. Shared host keys and Redis-backed session state for replicas. Internal interfaces for tenant routing, identity, client metadata, audit submission, and tenant- and subject-scoped Authorization data operations. |
| U2 | U1 | Tenant routing, identity and sign-in interfaces, audit event submission, and the Authorization store's export and erasure contract. Account tests exercise the shared contract with seeded authorization data and can replace external providers. |
| U3 | U1 | Issuer, client registry, validation, audit event submission, and the same Authorization store. Reference clients use fixture policy and base sign-in. Contract tests verify coverage of user-bound grant and token records from added flows. |
| U4 | U1, U2, U3 | Base routing and audit interfaces, account and provider operations, client registry and policy operations, and shared access-token validation. Storage-tier moves use the component interfaces and isolated test databases. |
| U5 | U1, U2, U3, U4 | Schema definitions and migrations from each owning component. Catalog routes for pruning and component event sources for end-to-end telemetry checks. |
| U6 | U1, U2, U3, U4, U5 | Application and migration executables, schema and telemetry outputs, and sample fixtures. Integrated checks exercise replica failover and the privacy workflow against records created by account and OAuth flows. |

## Integration boundaries

Component owners provide in-process contracts to other parts of the application. The sample clients use the public protocol and API surfaces. The separate migration job consumes schema artifacts and configured database routes. Runtime flows export telemetry through OpenTelemetry to an observability platform. The application and verification suites can use a test collector before full observability integration is available.

Each unit's tests use only its code, declared dependencies, and fixtures or test doubles at external boundaries. End-to-end release checks explicitly depend on the assembled system. The dependency table leaves the choice of delivery sequence to Delivery Planning.

## Sources

- [Approved decomposition plan](units-generation-questions.md#proposed-decomposition-plan)
- [Unit definitions](unit-of-work.md)
- [Domain components and ownership](../domain-design/components.md)
