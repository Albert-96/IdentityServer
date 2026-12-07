# U2 Infrastructure Specification

## Deployment

| Facet | Choice | Rationale |
| --- | --- | --- |
| Compute | Extend the existing issuer image. Use at least two interchangeable replicas for production-shaped verification, with separate budgets for authentication and background privacy work. | Retains the approved one-application deployment and permits cross-replica authentication. |
| Networking | Use the existing trusted ingress and fixed HTTPS issuer origin. Keep SQL, Redis, key and export storage, probes and collector on restricted paths. Use allow-listed C06 egress for each provider and operation. | Unauthorized services and unapproved destinations stay outside the issuer trust boundary. |
| Storage | Route the account, grant, credentials, jobs and audit references through approved tenant stores. Use private encrypted storage in the approved tenant region for exports, with application authorization for retrieval. | Preserves tenant and subject scope, independently controlled expiry, and restore control. |
| Environments | Use disposable SQL, Redis, a fixture OIDC provider, test message delivery and a controllable clock. Keep environment policies, secret references and independently configured retention values outside the image. | Supports local verification and keeps real provider accounts and production data out of tests. |
| Provisioning | Describe resources by their interfaces until the target provider and region are selected. Bind the same image to those capabilities in the authorized environment. | Preserves self-hosted and cloud portability and the deployment hold. |
| Sizing | Measure at the agreed expected peak. Allocate separate pools and budgets for SQL, Redis, worker leases, password work and provider egress. | Adds capacity to the constrained resource while protecting interactive paths. |

## Infrastructure Services

| Service | Role | Configuration | Notes |
| --- | --- | --- | --- |
| Issuer ingress and probes | load-balancer | Fixed public issuer origin. Allow-list header senders and expose private readiness endpoints. | Traffic admission confirms that all serving replicas enforce the credential-version rule before U2 reset writes are enabled. |
| SQL Server | database | Tenant-routed Identity and Authorization tables, indexed by tenant and object identity, with separate catalog provisioning and versioned migrations. | Verify new fields and indexes with populated U1 data. Enable reset writes after reader enforcement has been verified everywhere. |
| Redis and shared protection keys | cache and coordination | Isolated environment namespace, bounded expirations, protected key storage and scoped application identity. | Facilitate cross-replica session use and handoff. Authoritative credential, grant and revocation decisions remain tenant-bound. |
| Privacy artifact store | protected storage | Tenant-qualified object identifiers, private ACL, encryption, explicit policy-revision metadata, and per-item expiry. Allow only the authorized application path and cleanup identity. | Enforce retrieval expiry even with overdue physical deletion. Include object versions, backups and abandoned work in reconciliation. |
| Erasure recovery evidence | protected recovery ledger | Persist the approved minimal replay evidence by tenant and request identity, with an independently recoverable checkpoint or journal beyond the restored database. | Restore only to quarantine. Reconcile erasures newer than the backup using verified evidence before admitting access. If evidence is expired or incomplete, keep the affected restore isolated until a compliant recovery source or operator decision is available. |
| OIDC and messaging | external integration | Replaceable adapters, approved provider and destinations, bounded calls, vault-managed secrets. | Fixture provider and mail sink are for verification. Production provider onboarding is a separate operational decision. |
| OTLP collector | telemetry | Authenticated endpoint routing safe Tier 1, 2 and 3 streams to approved stores. | Restrict dashboard and alert access. Keep PII and credentials out of Tier 2 and Tier 3. |

## Shared Infrastructure

| Shared Resource | Owner Unit | Consumer Units | Access Boundary |
| --- | --- | --- | --- |
| Shared host, key ring, session namespace and tenant routing | U1 | U2–U6 | Trusted issuer service identities and verified tenant scope. |
| Tenant privacy artifacts and operation evidence | U2 | U5, U6 | Approved policy, residency and role-specific runtime, recovery and release verification identities. |
| Authorization grant and subject data | U1 and U2 | U3, U6 | Keep grant persistence in Authorization. U3 consumes its state and stores records through the shared contract. |
| Migration execution and telemetry platform | U5 | U1–U4, U6 | Separate migration authority and approved log access outside application endpoints. |

## Sources

- [U2 non-functional design](../nfr-design/security-design.md), [reliability design](../nfr-design/reliability-design.md), and [review](../nfr-design/reviews/review-01.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md) and [unit definitions](../../../inception/units-generation/unit-of-work.md)
- [Domain components](../../../inception/domain-design/components.md) for ownership and [functional specification](../functional-design/functional-spec.md) for the tenant, session and privacy boundaries
