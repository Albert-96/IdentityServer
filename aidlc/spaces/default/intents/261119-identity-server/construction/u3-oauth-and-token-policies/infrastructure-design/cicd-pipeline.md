# U3 build and delivery pipeline

| Order | Stage | Evidence |
|---|---|---|
| 1 | Build the shared .NET 11 host and run repository analyzers | Use the pinned SDK and lock files. |
| 2 | Run unit and local integration verification | Cover grants, concurrency, resource authorization, dependency failure, C09 and C10 using isolated test state. |
| 3 | Validate the package with the shared release workflow | Scan build artifacts and preserve the separate migration artifact. |
| 4 | Qualify capacity and infrastructure failover when representative infrastructure exists | Run both approved workload rates and test replica, store and recovery behavior. Track as deferred from the local U3 cycle. |

Use development secrets on the local computer. Deployment and release promotion depend on the existing project decision. Rehearse rollback and recovery in the future verification environment before release.
