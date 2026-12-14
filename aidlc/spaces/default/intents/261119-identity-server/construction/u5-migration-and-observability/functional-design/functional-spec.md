# U5 Functional Design

## Schema upgrades and rollback rehearsal

Apply BR1.1–BR1.2. The operator creates the backup under the SOP and starts the executable with a target and a versioned manifest. The executable checks target identity and schema compatibility. It obtains exclusive execution per physical target and reconciles the journal with database migration history before executing the next unapplied step. Record completion or recovery-required per catalog, pooled database and each active dedicated store. On uncertain results, inspect authoritative version state before resuming. Rehearse rollback or restore under the SOP and verify version parity before releasing the host.

## Scheduled authorization pruning

Apply BR1.3. Resolve active routes and process pooled tenants and active dedicated stores under the authoritative tenant boundary. Pause affected work during tenant moves. Use bounded batches, cancellation and per-target failure reporting. Prune eligible expired authorization and token records in an order that preserves valid relationships and excludes unexpired records. Resume without duplicating work.

## Telemetry and audit

Apply BR2.1–BR2.5. Accept sanitized Tier 2 records only after recoverable persistence. Keep their stable event identity across retries. Delivery workers report transient, permanent and partial OTLP outcomes, preserving recoverable pending state and operator visibility. Tier 1 uses redacted request URLs and restricted access. Tier 3 contains safe application failures, integration errors, job outcomes and abuse signals. Tier 4 contains metrics and traces. Tests cover encoded URLs, denied Tier 1 access, correlation and sanitized export. Accepted records must be immutable on the observability platform. U6 verifies release readiness against the assembled build.

## Inputs

[Unit definition](../../../inception/units-generation/unit-of-work.md) · [Story map](../../../inception/units-generation/unit-of-work-story-map.md) · [User stories](../../../inception/user-stories/stories.md) · [Requirements](../../../inception/requirements-analysis/requirements.md) · [Component catalogue](../../../inception/domain-design/components.md) · [Contracts C10–C14](../../../inception/contract-design/contract-summary.md) · [Backup decision](functional-design-questions.md)
