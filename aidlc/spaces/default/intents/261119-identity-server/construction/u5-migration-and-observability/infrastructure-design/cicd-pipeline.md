# U5 build and delivery pipeline

| Order | Verification |
|---|---|
| 1 | Restore locked packages and build host and migration artifacts with shared pins. |
| 2 | Run local migration, pruning and observability tests against disposable SQL, Redis and a synthetic collector. Exercise process restart, partial or uncertain response, simultaneous audit dependency outage, and existing unit regressions. |
| 3 | Rehearse operator backup and restore with schema parity on all local target types. Package the migration executable separately. |
| 4 | Verify configured retention, protected queries and alerts on the chosen production platform before promotion. Release promotion remains pending the project decision. |
