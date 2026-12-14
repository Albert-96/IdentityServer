# Scalability requirements

- **NFR3.1** Validate shared dependency sizing against the inherited launch and design-horizon workloads, including log buffering and pruning in parallel. Measure spool growth and database locking without permitting unbounded queues.
- **NFR3.2** Enumerate each active pooled and dedicated target exactly once per scheduled scan, track each tenant within pooled storage, and enforce bounded work per batch and target. Preserve unexpired dependent records.
