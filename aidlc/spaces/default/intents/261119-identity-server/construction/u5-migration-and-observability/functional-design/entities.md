# U5 entities

| Entity | Owner | Identity and lifecycle |
|---|---|---|
| Migration artifact | Owning unit | Component and migration IDs, predecessor, target, compatible host version and integrity digest. Immutable for a release. |
| Migration run | Schema Operations | Run ID, target route, manifest digest, applied step and outcome. Retain enough evidence to distinguish completed, resumable and recovery-required states. |
| Prune run | Service Operations | Run ID, cutoff, authoritative target snapshot and outcome per store. Check current route eligibility before each batch. |
| Pending audit event | Audit | Stable event ID, allow-listed payload, accepted time and delivery state. Retry with the original event ID. |
| Signal batch | Observability export | Signal tier, delivery status and safe result counts. Partial success records both accepted and rejected counts. |
