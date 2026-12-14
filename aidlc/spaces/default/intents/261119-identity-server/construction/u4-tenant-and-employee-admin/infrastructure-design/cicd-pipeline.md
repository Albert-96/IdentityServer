# U4 build and delivery pipeline

| Stage | Gate |
|---|---|
| Build | Locked .NET restore, shared host and UI builds, analyzers and dependency checks |
| Local qualification | Unit and integration tests with disposable catalog, pooled and dedicated databases. Verify stale admission, drain, restart and cutover, access separation and audit retry. |
| Packaging | Verify shared image and separate migration job. Keep configuration and secrets external. |
| Platform qualification | Run multi-zone resilience and workload qualification when representative infrastructure exists. Promotion follows the existing release decision. |

Rehearse rollback and recovery with persisted route and move state and disposable data before release.
