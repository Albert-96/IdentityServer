# Scalability design

- **NFR3.1** Use bounded audit storage and delivery concurrency. Maintain separate worker pools for schema operation, pruning and delivery. Measure spool growth and SQL contention under inherited workload targets.
- **NFR3.2** Deduplicate physical targets and process pooled subjects through tenant-scoped batches. Recheck authoritative admission before each batch and hold it through commit. Preserve unexpired dependents when pruning authorization records.

[Scalability requirements](../nfr-requirements/scalability-requirements.md)
