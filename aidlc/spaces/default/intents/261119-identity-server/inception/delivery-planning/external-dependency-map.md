# External Dependencies

A Bolt is one build pass over a unit with a demo and verification. The browser sign-in Bolt uses local configuration and test data. The entries below identify dependencies for later integration or release work. Production owners and lead times need confirmation.

| Dependency | Planned owner | Needed for | Timing and fallback |
|---|---|---|---|
| Stable runtime, base image, data packages, Angular and PrimeNG v21 | Build owner | Bolt 1 and release packaging | Confirm compatible versions before pinning. Validate in development and CI with the same dependency versions. |
| SQL Server test targets, Redis, and persistent Data Protection key storage | Environment owner | Bolt 1 local verification and Bolts 4–6 operational checks | Start with disposable infrastructure. Confirm production configuration and availability before replica and cutover rehearsals. |
| External OIDC registrations and email or SMS provider test access | Tenant integrator and messaging owner | Bolt 2, with key-retrieval cases in Bolt 3 | Exercise adapters against fixtures first. Wait for approved credentials and outbound endpoints before verifying live providers. |
| Published management API idempotency replay window | Management API and data retention owners | Bolt 4 | Agree the window during implementation design before freezing client guidance and repeat-request acceptance cases. |
| Collector, observability platform, and audit access and retention configuration | Operations owner | Bolt 5 and release evidence in Bolt 6 | Use a test collector for local checks. Verify protected audit storage, authorized search and export, and failure reporting on the selected platform. |
| CI and test environments, conformance and security assessment | Release owner and independent assessors | Bolt 6 launch evidence | Schedule external checks before launch and use local rehearsals while access is pending. |
| Promotion rules and production authorization | Release decision owner | Production release after Bolt 6 | Deployment stays on hold pending the decision. Use isolated environments for rehearsals. |

No fixed release date or external delivery commitment has been supplied. [Contract dependencies](../contract-design/contract-summary.md#open-questions)
