# U3 Code Generation Plan

## Summary

- Builds: OAuth client and resource policy, protocol grants, token formats and validation, rotation, privacy and audit.
- Touches: Shared host, application, domain and infrastructure projects, tenant migrations if needed, reference clients and U3 test projects.
- Tests: 5–8 cases per component plus local integration coverage of protocol, tenant and persistence boundaries. Peak capacity and infrastructure failover are deferred.

## Implementation steps

- [x] Step 1. Inventory existing OpenIddict grant and endpoint handlers, tenant storage, migrations, C03 validation, C09 privacy operations and C10 audit. Use the pinned .NET 11 setup. Confirm exact reusable representations before adding schema. Resolve C03’s validated subject-kind and trusted request-context requirements against its current callers before extending the contract. **US4.1–US4.6, US3.5, US5.5.**
- [x] Step 2. Bootstrap U3 xUnit unit and local integration projects, using pinned repository packages and lock files. Verify isolated SQL catalog and tenant data and a per-run Redis namespace. Fail fixture setup if isolation cannot be established. **NFR7.2.**
- [ ] Step 3. Implement the [approved entity model](../functional-design/entities.md): ClientRegistration, ClientCredential and ApiResourcePolicy configuration; existing Grant and user, tenant, session bindings; ProtocolTransaction status, expiry and proof binding; TokenRecord subject kind, format and ownership; RefreshFamily current generation, expiry and status; and SigningKeyVersion lifecycle and key reference. Add only schema and indexes needed for these entities. Map device user code and poll timing to device protocol state under US4.4, and previous generation grace deadline to durable rotation state under US4.6. **US4.1–US4.6, US3.4, US3.5, US6.2.**
- [ ] Step 4. Write and run data model tests for tenant keys, migration round trip, state concurrency constraints, and rollback behavior. **US4.4, US4.6, US3.5.**
- [ ] Step 5. Implement repository operations for durable single-use state, atomic refresh advancement, session and grant revocation, C09 all-user-grant coverage and durable device approval. Confirm the actual OpenIddict and C09 transaction boundary before exposing successful issuance. Preserve C09 export and erasure behavior and fail closed when authoritative state is unavailable. **US4.4, US4.6, US3.4, US3.5.**
- [ ] Step 6. Write and run repository tests for transaction abort, parallel refresh and redemption, session invalidation, opaque revocation and two tenants with the same subject. **US4.4, US4.6, US3.4, US3.5.**
- [ ] Step 7. Implement protocol policies for public PKCE, service subject, device approval and polling, signed assertions, PAR, managed credentials and exchange with separate employee authorization. Implement DPoP proof binding and shared atomic replay protection. Require fail-closed replay handling during unavailable or untrusted replay state. Implement policy selection for JWT, JWE and opaque tokens, staged signing rotation, and sanitized audit. Carry forward the documented offline-token expiry semantics and require online validation where immediate revocation is mandatory. **US4.1–US4.6, US3.4, US5.5, US6.2.**
- [ ] Step 8. Write and run business logic tests for tenant, audience, client, grant, scope and subject-kind boundaries, grace, DPoP, format selection, C10 redaction and signing overlap. **US4.1–US4.6, US5.5, US6.2.**
- [ ] Step 9. Wire issuer endpoints, discovery, JWKS, UserInfo, revocation and introspection, and resource adapters. Preserve existing confidential sign-in. Enforce DPoP binding with trusted server-derived request context across enabled formats, and deny service subjects at user-only endpoints. **US4.1–US4.6, US3.4.**
- [ ] Step 10. Write and run local API and reference client integration tests for happy and negative paths per grant, prior web-client compatibility, JWT/JWE/opaque policy enforcement and cross-tenant denial. Exercise concurrency and unavailable dependencies locally. **US4.1–US4.6, US3.4.**
- [ ] Step 11. Implement issuer device approval UX with stable test selectors, authorized tenant and user context, and accessible approve and deny actions. **US4.4, NFR8.1.**
- [ ] Step 12. Write and run local device approval checks for authenticated success, denial, wrong tenant, expiry and repeat interaction. **US4.4, NFR8.1.**
- [ ] Step 13. Verify existing host packaging, configuration and migration integration using local settings. Document exact commands, source paths, traceability and deferred platform evidence. **US6.2, NFR7.1, NFR9.1.**

## Deferred verification

The 100 and 1,000 requests/second benchmark and infrastructure failover qualification remain deferred until representative infrastructure is available. U6 owns integrated release verification under the story map.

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
