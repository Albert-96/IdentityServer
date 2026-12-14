# U5 business rules

| ID | Rule |
|---|---|
| BR1.1 | The operator creates the applicable backup under the SOP before starting the separate migration executable. Schema Operations verifies the migration manifest, target version and host compatibility. |
| BR1.2 | Serialize migrations per physical target. Journal each result and reconcile against authoritative migration history after interruption. Stop on incompatible versions or ambiguous state requiring recovery. |
| BR1.3 | Prune only eligible expired records, in limited batches against currently authorized active pooled and dedicated routes. Preserve unexpired records and report partial failures by target. |
| BR2.1 | Accept only C10 event fields. Assign one stable identity per event and persist accepted payloads for recoverable delivery. Apply producer or platform scope and omit the target tenant for platform events. |
| BR2.2 | Submit OTLP through an authenticated endpoint. Retry eligible transient failure with stable identity. Surface permanent and partial failures through diagnostics and operator evidence. Partial success does not replay the original batch. |
| BR2.3 | Emit one record per applicable event in the correct stream. Tier 1 alone contains client IP and user agent, under restricted access. Redact URL secrets including encoded values. Tier 3 contains safe classification and outcome. |
| BR2.4 | Correlate all log tiers with timestamp and trace context. Keep trace IDs out of metric labels. Grant search and export only through the observability platform. |
| BR2.5 | Alert on sign-in failures, token errors and interrupted operations. Verify alert evidence and migration/restore rehearsal against the release handoff. |
