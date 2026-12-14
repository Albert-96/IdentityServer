# U5 Code Generation Plan

## Summary

- Builds: Separate schema migration executable, tenant-safe pruning, durable audit delivery, telemetry controls and independent outage reporting.
- Touches: Shared host, application, SQL persistence, telemetry configuration, migration executable and U5 test projects.
- Tests: 5–8 cases per component plus local database, receiver and outage integration coverage.

## Implementation steps

- [x] Step 1. Inventory current migration history, admission fences, audit producers and telemetry exporters. Reuse existing tenant routing and version pins. **US5.5, US6.1, US6.3.**
- [x] Step 2. Bootstrap U5 unit and local integration projects with disposable SQL catalog, pooled and dedicated targets, Redis and a synthetic authenticated OTLP receiver. **NFR7.1.**
- [x] Step 3. Implement migration journal fields for run ID, canonical target identity, manifest digest, migration ID, predecessor, outcome and checkpoint. Add audit spool fields for existing producer event ID, bounded sanitized payload, batch membership, status, outcome counts and operator disposition evidence. Reuse existing durable administrative outbox where compatible. **US5.5, US6.3.**
- [ ] Step 4. Write and run data model tests for identity uniqueness, target binding, journal bootstrap, bounded custody and authorized reconciliation. **US5.5, US6.3.**
- [x] Step 5. Implement canonical target coordination for schema upgrades, moves and pruning. Hold authoritative tenant admission and write fencing through prune commit. Verify migration history on restart and preserve unexpired dependencies. **US6.1, US6.3.**
- [ ] Step 6. Write and run persistence tests for stale routes, lease loss, overlapping maintenance, unexpired dependents and restart after a partially executed run. **US6.1, US6.3.**
- [x] Step 7. Implement bounded post-commit audit submission. Keep sensitive administrative changes available during audit outages, retry only saved events, and record independent sanitized incident evidence for unsaved records. Retain partial or uncertain batches until authorized, durable operator disposition. **US5.5, US6.3.**
- [ ] Step 8. Write and run delivery tests for saturation, dual outage and restart, duplicate IDs, partial and uncertain responses, and reconciliation before reclaiming space. **US5.5, US6.3.**
- [x] Step 9. Wire the migration executable and pruning scheduler, per-stream retention configuration, redaction, restricted telemetry and independent degradation reporting. Keep the backup step in the operator SOP. **US5.5, US6.1, US6.3.**
- [ ] Step 10. Write and run end-to-end tests for schema upgrades and local restore rehearsal, pruning, telemetry access boundaries, encoded redaction, and alert and correlation behavior. **US5.5, US6.1, US6.3.**
- [ ] Step 11. Verify locked build and release artifacts. Record local evidence, traceability and checks deferred until production observability infrastructure exists. **NFR7.1, NFR9.1.**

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
