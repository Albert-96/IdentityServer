# Delivery Risks and Sequencing

A Bolt is one build pass over a unit with a demonstration and verification. Sequence the Bolts by dependency and the user's value preference. The smallest approved browser sign-in slice comes first to verify the integration among tenant resolution, the issuer, and the sample API. Account workflows come next so invitations, stronger sign-in, and recovery can be verified before expanding client profiles.

| Bolt | Sequence rationale | Early evidence |
|---|---|---|
| 1 · Browser sign-in | Prove the shared host and first sign-in path before building on those interfaces. | Real browser flow, valid token accepted, wrong-tenant token denied. |
| 2 · Sign-in and accounts | The user prioritized onboarding and stronger sign-in after the first slice. | Invite activation, tenant-specific policy, recovery, and session controls. |
| 3 · OAuth clients and tokens | Extend client reach after the browser baseline. U2 and U3 can test independently using U1. The current construction choice is serial. | Reference clients, token policy checks, and shared privacy contract coverage. |
| 4 · Administration | Integrates the account and OAuth capabilities through authorized operations. | Tenant isolation, scoped administration, interrupted provisioning and secret recovery. |
| 5 · Migration and observability | The migration job and operational checks need the component schemas and event sources. | Database rehearsal and sanitized telemetry with visible delivery failures. |
| 6 · Packaging and verification | Exercises the assembled application and migration job for release. | Artifact-linked launch evidence, replica failover, and end-to-end privacy checks. |

## Risks to verify

| Risk | Control and evidence | First affected Bolt |
|---|---|---|
| Runtime and dependency compatibility | Verify the .NET 11 SDK and image with stable OpenIddict, EF Core and SQL Server. Build the Angular product UI against PrimeNG v21 and check accessibility. | 1 |
| Cross-tenant data, session, or token use | Run explicit negative cases with equal resource identifiers in two tenants. Exercise issuance, resource lookup and storage routing independently. | 1, then 3–4 |
| External federation or key metadata uses an unapproved destination | Exercise approved hosts, destination rejection, and redirect rejection with controlled provider fixtures. | 2–3 |
| Duplicate writes, stale edits, or lost one-time secrets | Exercise concurrent edits and ambiguous outcomes. Verify credential metadata and controlled recovery through the authorized API. | 4 |
| Audit delivery is partly accepted or acknowledgement is lost | Surface failures and keep stable event identifiers in v1. Detailed receiver deduplication and per-event reconciliation are accepted deferred work. | 5 |
| Schema changes or replica loss disrupt operation | Rehearse upgrades and restore on disposable targets. Verify shared keys, Redis sessions, and signing-key overlap on the assembled system. | 5–6 |

The sequence is recorded in the [delivery plan](bolt-plan.md). Runtime construction follows the approved [dependency graph](../units-generation/unit-of-work-dependency.md) and recorded serial, unit-by-unit setting.
