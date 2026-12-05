# Code Generation Plan · Browser Sign-in

## Summary

- Builds: The .NET 11 Identity Server browser sign-in slice, an Angular and PrimeNG v21 registration and sign-in UI, and a sample app and API for verification.
- Touches: New solution and build configuration, production source under `src/`, test hosts under `samples/`, and U1-specific tests and local environment tooling.
- Tests: 46 planned unit tests, at least 10 integration cases, and four real browser and API checks.

## Boundary and prerequisites

Wait for the user's plan approval before any application or test code is written. Target .NET 11 and use the approved Angular and PrimeNG v21 UI controls. Use the verified workstation prerequisites in Step 1 for local development and testing. Deployment stays on hold. Report verification blocked by missing fixtures separately from passed checks.

Scope the work to U1 and keep the full management API, later client profiles, production infrastructure, and release deployment for their approved units. Keep the existing user-owned project documents intact. Use the same Identity Server executable for the issuer and product UI, with a separate sample client and API for testing. Plan steps below use test-after. Implement each layer and then write and run its tests.

## Implementation steps

- [x] **Step 1 · Project structure and prerequisites (US1.1–US1.3, NFR7.1, NFR9.1).** Set up the .NET 11 solution, package and SDK pins, application host, the Angular/PrimeNG v21 project, and isolated sample hosts. Verify OpenIddict and EF Core SQL Server compatibility during restore.
  - **Modular monolith and Clean Architecture.** Use one ASP.NET Core host for the issuer and same-origin UI. Organize Tenant, Identity, ClientRegistry, Authorization, AdminPermissions, and Audit by responsibility. Keep business rules and dependency interfaces in Domain and Application, with dependencies pointing inward. Place EF Core and Redis adapters in Infrastructure and wire them through ASP.NET Core dependency injection. Connect the application use cases through the ASP.NET Core and OpenIddict pipelines. Keep the sample client and API as separate test hosts.
  - **Selective CQRS.** Use separate application commands and tenant-scoped query models for workflows such as registering a confidential client and reading tenant or client registration details. Call handlers in process and use the same tenant-routed SQL Server databases for reads and writes. Check current tenant, client, membership, and policy state before issuance. Keep one-time code redemption in the OpenIddict flow with atomic consumption in its authoritative store.
  - **Local environment.** Use the verified .NET SDK 11.0.100, Node.js 24.18.0, npm 11.3.0, local SQL Server with Windows authentication, and Redis at `127.0.0.1:6379`. The SQL Server check used `master` to verify connectivity. Create disposable catalog and pooled databases for the tests, and apply migrations only to those fixtures. Reuse the trusted localhost development certificate and the existing npm Playwright setup where compatible. Check the .NET browser project's pinned Playwright browser requirements once restored.
  - **Local origins and secrets.** Document one local HTTPS issuer origin shared by test replicas, with distinct and exact HTTPS sample callback and API origins. Keep fixture configuration, TLS, and test credentials separate from production. Store test credentials and keys in protected local configuration.
- [x] **Step 2 · Test runner bootstrap (NFR7.1, NFR8.1).** Create U1-specific .NET unit, integration and browser test projects with xUnit, a Playwright browser install plan, and an Angular unit-test configuration. Prepare fixtures and verify the commands in the test instructions after prerequisites are available.
- [x] **Step 3 · Data model and database behaviour (US1.1–US1.3, US2.1, US2.2, US3.5, US5.5 and US6.2; BR1.1–BR5.2 as applicable).** Implement the entity groups below. Add the initial versioned catalog and pooled-test schema migrations and tenant-qualified uniqueness and relationship constraints. Use the framework-managed code and token stores to enforce single use and persisted subject and session binding. Apply migrations only to isolated test databases during U1.
- [x] **Step 4 · Data model tests (AC1.1.1, AC1.2.1, AC2.1.2, AC3.5.1).** Write and run migration, uniqueness, composite tenant reference, transactional code consumption and isolation integration cases against disposable SQL Server.
- [x] **Step 5 · Repository and shared state (BR1.1, BR2.1, BR2.2, BR2.4, BR3.2, BR4.2, BR5.2).** Implement tenant-resolved catalog and data access, test registration persistence, scoped authorization export and erasure, shared session and rate-limit state, and sanitized audit submission. Resolve tenant routes before querying their data. Scope keys and records by deployment and tenant.
- [x] **Step 6 · Repository tests (AC2.1.1, AC3.5.1, AC5.5.1, AC6.2.1).** Write and run SQL Server and Redis integration checks with matching identifiers in two tenants, expiry, conditional writes and replay, a two-instance session fixture and safe behavior during shared-state unavailability.
- [x] **Step 7 · Business logic (US1.1, US1.2, US2.1, US2.2, US3.5, US5.5).** Implement authorized registration, tenant discovery, local credential and membership verification, explicit tenant-owned first-party exemption, issuer-side session and request binding, sanitized event construction, and controlled failures. Keep approval for every callback, grant and scope tenant-bound.
- [x] **Step 8 · Business logic tests (AC1.1.1, AC1.2.1, AC2.1.1, AC2.1.2, AC2.2.1, AC3.5.1, AC5.5.1, AC5.5.3).** Add and run the component test sets for Tenant, Identity, AdminPermissions, ClientRegistry, Authorization and Audit described in the test instructions.
- [x] **Step 9 · Endpoint and protocol layer (US1.1–US1.3, NFR1.1–NFR1.3).** Connect same-origin registration and sign-in handlers, discovery and issuer keys, authorization-code request and redemption, and sample API validation. Enforce HTTPS, server-side CSRF checks on browser writes, exact redirects, S256 PKCE, single-use codes, shared throttling, and issuer, expiry, audience, scope and tenant checks. Bind back-channel redemption through the stored authenticated session and subject. The token endpoint does not rely on a browser cookie.
- [x] **Step 10 · Endpoint tests (AC1.1.1–AC1.3.1, AC2.1.2, NFR1.1–NFR1.3).** Add and run API validation unit tests and integration tests for incorrect tenant, scope, audience, credential/CSRF failure, replay, cross-replica throttle and controlled Redis failure.
- [x] **Step 11 · Frontend (US1.1, US1.2, US2.1, US2.5).** Build Angular registration, discovery and credential views using PrimeNG v21 controls and directives. Preserve the intended browser context and non-secret correction inputs, and support field errors, pending state, keyboard access and accessible feedback. Add stable `data-testid` attributes to interactive controls.
- [x] **Step 12 · Frontend tests and browser flow (AC1.1.1, AC1.2.1, AC1.3.1, AC2.1.1, AC2.5.1).** Add and run UI state, error and accessibility tests. Exercise real confidential client registration, browser Authorization Code with PKCE, successful API access, and wrong-tenant denial as an integrated fixture.
- [x] **Step 13 · Environment and build packaging (NFR4.1, NFR5.1–NFR5.3, NFR9.1).** Document and add local environment configuration, an application image build recipe and an isolated fixture setup. Keep application secret references out of tracked config and keep sample app and API out of the Identity Server image. Prepare an actual candidate checkpoint verification command after the build exists. Deployment stays on hold.
- [x] **Step 14 · Documentation and traceability.** Record run instructions, tested outcomes, environment gaps, and the Unit source manifest and traceability. Update the framework's own delivery artifacts for this unit. Present executable evidence and any unresolved findings for the authorized checkpoint flow.

## Step 3 · Named data-model elements

| Entity | Fields used in U1 | Source and purpose |
|---|---|---|
| TenantRecord | TenantId, Slug, DisplayName, Status, IsolationTier, Region, ConnectionReference | FR1–FR4 and BR2.1, tenant discovery and trusted routing. |
| EmailDomainMapping | MappingId, TenantId, Domain | FR2 and BR2.1, unique and ambiguous domain candidates. |
| User | TenantId, UserId, Email, UserName, Status, AccountKind, CredentialReference | FR5 and BR2.2. Use normalized user lookup and protected password verifier. |
| AdminRoleGrant | RoleGrantId, PrincipalId, TenantScope, Role, Permissions | FR26 and BR1.1, authorized test registration. |
| Application | ApplicationId, TenantId, ClientId, ClientType, RedirectUris, PostLogoutRedirectUris, Grants, Scopes, FirstParty, SecretMetadata | FR17–FR18 and BR1.2. Use a tenant-and-client key and protected secret verifier. |
| ApiScope and ApiResource | ScopeId, TenantId, Name, Claims, ResourceId; ResourceId, TenantId, Name, TokenPolicy | FR19–FR20 and BR3.1. Apply same-tenant scope and expected audience policy. |
| AuthorizationRequest | RequestId, TenantId, ApplicationId, ClientId, RedirectUri, CodeChallenge, Scopes, State, Nonce, CodeDigest, Status, Expiry | FR15.1 and BR2.3–BR2.4. Persist the authenticated subject and SessionId association required by NFR1.2 in the protected authorization/code context. |
| Grant, Token and Session | GrantId, TenantId, UserId, ApplicationId, Scopes, Status; TokenId, TenantId, GrantId, Status, Expiry; SessionId, TenantId, UserId, Status, Expiry | FR1, FR14, FR15.1, BR2.4, BR3.2 and BR4.2. Tenant-qualified references and stable protected identifiers enable scoped privacy operations and replica continuity. |
| AuditEvent | EventId, Scope, TargetTenantId, ActorUserId, ObjectId, EventType, Outcome, Timestamp, TraceId, AuthMethod, SafeReasonCode, CrudAction, ObjectType | FR27, BR5.1 and BR5.2. Use stable event identity and allow-listed data per event type. |

Entity identifiers, tenant-qualified unique constraints, framework concurrency state for single-use code redemption, and protected secret verifiers implement the named stories and rules. Keep key material and the tenant's already-approved first-party consent setting in scoped environment and tenant policy configuration.

## Sources

- [Delivery plan and pre-coding instruction](../../../inception/delivery-planning/bolt-plan.md#before-application-coding)
- [Unit definitions](../../../inception/units-generation/unit-of-work.md)
- [Requirements and business rules](../functional-design/rules.md)
- [Entity model](../functional-design/entities.md)
- [Functional specification](../functional-design/functional-spec.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
- [Frontend design system](../../../inception/refined-mockups/design-system-mapping.md#frontend-implementation)
- [Infrastructure and tooling prerequisites](../infrastructure-design/infrastructure-specification.md)

## Testing Contract

```json
{
  "version": 1,
  "methodology": "test-after",
  "source": "team",
  "ordering": "Implement each applicable testable layer, then write and run that layer's tests.",
  "scope": "classic",
  "test_strategy": "standard",
  "project_type": "greenfield",
  "applicable_notes": [
    {
      "layer": "org",
      "text": "We treat tests as a first-class deliverable in every Bolt. The specific\nmethodology (TDD, BDD, ATDD, or classic test-after) is affirmed at\npractices-discovery and recorded in `team.md` under this heading with explicit\n`Methodology` and `Ordering` fields; Code Generation resolves those fields\nindependently from coverage, tooling, and scope notes.\n\nWhen no posture has been affirmed, our default per scope is:\n- **Methodology**: test-after\n- **Ordering**: implement each applicable testable layer, then write and run\n  that layer's tests.\n- `mvp`, `enterprise`, `feature`, `infra` add an 80% line-coverage\n  floor and CI execution before merge.\n- `bugfix`, `security-patch` add a targeted regression for the specific\n  bug/vulnerability and require the existing suite to remain green.\n- `express` uses the Minimal strategy: requirement-driven unit tests (one per\n  requirement, with a happy-path floor per component); existing tests remain\n  green.\n- `poc`, `refactor`, `workshop`, `classic` add no extra new-test floor and require the\n  existing suite to remain green.\n\nThe active `Test Strategy` still applies in every scope and determines test\nvolume/types. Scope floors are additive; they never reduce or replace the\nselected strategy.\n\nBuild and Test verifies defined coverage floors and affirmed quality targets;\nthey may not be weakened to make a step pass.\n\nAffirm a stricter posture in `team.md` if the team commits to one."
    },
    {
      "layer": "team",
      "text": "- **Methodology**: test-after\n- **Ordering**: Implement each applicable testable layer, then write and run that layer's tests.\n- **Methodology evidence**: The team selected test-after per layer during the interview.\n- The PRD calls for unit and integration tests for every flow, OpenID conformance before launch, and dependency and container scanning in CI."
    }
  ],
  "obligations": {
    "strategy": "standard",
    "strategy_volume": [
      "Five to eight tests per component.",
      "Unit tests plus integration tests for key boundaries.",
      "Add E2E, performance, or security tests when requirements demand them."
    ],
    "scope_floor": [
      "Keep the existing test suite green.",
      "This scope adds no extra new-test floor beyond the selected test strategy."
    ],
    "combination_rule": "Apply every selected-strategy obligation and every scope-floor obligation; neither replaces the other, and a targeted scope regression may add the narrowest necessary test type beyond the strategy default."
  },
  "plan_profile": {
    "methodology": "test-after",
    "runner_step": "Bootstrap the minimal test runner/configuration and record the exact unit-scoped command.",
    "runner_ready_before_first_test": true,
    "testable_layers": [
      "Data model / database behavior",
      "Repository / data access",
      "Business logic",
      "API / endpoint",
      "Frontend behavior"
    ],
    "steps": [
      "Project structure and production configuration skeleton.",
      "Bootstrap the minimal test runner/configuration and record the exact unit-scoped command.",
      "Data model / database behavior - implement.",
      "Data model / database behavior - write and run its tests after implementation.",
      "Repository / data access - implement.",
      "Repository / data access - write and run its tests after implementation.",
      "Business logic - implement.",
      "Business logic - write and run its tests after implementation.",
      "API / endpoint - implement.",
      "API / endpoint - write and run its tests after implementation.",
      "Frontend behavior - implement.",
      "Frontend behavior - write and run its tests after implementation.",
      "Environment/build configuration.",
      "Documentation and traceability."
    ]
  },
  "input_sha256": "sha256:f15dea6ee6bf7eafeed6afcd9623a807f39b9e448726b2671ca506cfe4e6c5d3",
  "contract_sha256": "sha256:0fd65cc09f610317b8b05055ae06e036fdd65141b6f2c8d97d49531f0a57893f"
}
```
