# U4 Code Generation Plan

## Summary

- Builds: Tenant lifecycle and storage moves, tenant administration, root bootstrap, employee support exchange and recoverable administrative audit.
- Touches: Shared host, application, domain, SQL persistence, migrations, Angular administration UI and U4 test projects.
- Tests: 5–8 cases per component plus local multi-host, pooled/dedicated store and browser integration coverage.

## Implementation steps

- [x] Step 1. Inventory existing tenant routing, grants, account and registry operations, support claims and audit contracts. Keep the shared issuer, package pins and U3 protocol compatibility. **US2.4, US5.1–US5.7.**
- [x] Step 2. Bootstrap U4 unit, integration and browser runners. Require disposable catalogs, separately addressable pooled and dedicated databases, isolated Redis and independently running local hosts. Verify target isolation before writes or cleanup. **NFR3.1, NFR7.2.**
- [ ] Step 3. Implement tenant route admission generation, persistent provision/move operation ID, phase, approved window, source/target route, scoped validation digest and cutover markers. Add tenant write-fence generation and operation-scoped recovery evidence. Extend employee and tenant grants only as required for tenant and role binding. Persist support request ID, actor, target tenant, time and outcome. Persist audit event ID, safe payload, delivery state and retry evidence for the recoverable C10 handoff. Add required catalog and tenant migrations. **US5.1, US5.5–US5.7, NFR3.3, NFR5.1.**
- [ ] Step 4. Write and run data model tests for uniqueness, upgrade/rollback, tenant-scoped integrity and protected evidence. **US5.1, US5.5–US5.7.**
- [ ] Step 5. Implement repository operations for idempotent provisioning, atomic initial roots, scoped administration, admission leases and write fencing. Fail closed on catalog unavailability and validate readiness. Separate application access from copy, migration and recovery access. Implement durable copy checkpoints and audit custody across cutover. **US5.1–US5.7, NFR3.3–NFR3.5.**
- [ ] Step 6. Write and run repository tests for conflicting operations, interrupted stages, stale routes, exact tenant copy verification, loss of catalog, rollback and C10 retry. **US5.1, US5.5, NFR3.3–NFR3.5.**
- [ ] Step 7. Implement policy for verified three-account bootstrap, restricted root maintenance, delegated roles and tenant-admin scope, provider and resource validation, read-only authorization and separate employee exchange. Use C05–C07 operations for user, client, scope, provider and consent changes. Enforce tenant shutdown during the agreed off-hours window and keep unaffected tenants active. **US2.4, US5.1–US5.7.**
- [ ] Step 8. Write and run policy tests for denial, grant conflicts, server-resolved support identity, validated employee credentials, bounded support token lifetime and inactivity during maintenance. **US5.1–US5.7.**
- [ ] Step 9. Wire restricted maintenance entry point, employee and tenant portal APIs, tenant management API, C08 support exchange and C10 event submission. Keep platform actions off the tenant management API and general exchange separate from support. **US2.4, US5.1–US5.7.**
- [ ] Step 10. Write and run local multi-host and API tests for full pause, drain, stale reads and writes, unchanged other tenant, exact cutover, restart, safe recovery, portal scope and support attribution. **US5.1–US5.7.**
- [x] Step 11. Implement accessible administration UI for lifecycle, account and provider management, read-only support and delegation. Identify interactive controls for automation. **US2.4, US5.1–US5.7, NFR8.1.**
- [ ] Step 12. Write and run browser tests for platform and tenant authorization, planned maintenance status, provider setup and keyboard and validation behavior. **US2.4, US5.1–US5.7, NFR8.1.**
- [ ] Step 13. Verify the shared build and migration contracts, then document exact local runs, traceability and release-environment evidence still to collect. **NFR7.1, NFR9.1.**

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
