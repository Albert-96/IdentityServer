# Architecture Decisions

## ADR-001 · Keep discovery and storage routing in Tenant

- **Context** — A single issuer serves tenants with separate database routes.
- **Decision** — Tenant owns discovery and routing through separate internal responsibilities. Identity verifies membership and tenant roles use the resolved context.
- **Consequences** — Callers share one source of tenant identity and storage configuration. Tenant needs explicit interfaces so lookup and routing can evolve independently.
- **Alternatives Rejected** — Separate sign-in discovery adds coordination. Resolving tenant independently from each entry point risks inconsistent rules.

## ADR-002 · Share permission vocabulary and business operations

- **Context** — Employee and tenant administrators overlap on user onboarding and differ in authority and allowed entry points.
- **Decision** — Administration applies distinct role grants and entry-point checks before invoking shared operations. Platform admins and tenant admins may use Tenant.CreateUsers, scoped to their allowed tenants. Tenant admins also manage their own tenant's client registrations through the portal and tenant-facing API. Those API operations require the tenant-admin scope alongside operation and resource permissions. Of the two roles, only platform admin uses Tenant.Profile.Edit. Global lifecycle operations remain employee-portal only.
- **Consequences** — Common validation lives in one place. Tests must cover revoked permissions, tenant mismatches, and attempts to call employee actions via the tenant API.
- **Alternatives Rejected** — Duplicating user operations invites divergence. Using one role policy erases the employee and tenant boundary.

## ADR-003 · Separate ownership of identity, clients, and token lifecycle

- **Context** — Accounts, application metadata, and grants change independently and have different tenant and lifecycle checks.
- **Decision** — Identity owns account state, ClientRegistry owns app and scope metadata, and Authorization owns grants, sessions and tokens. Synchronous reads inform issuance decisions. Audit and operational checks remain separate responsibilities.
- **Consequences** — Each record has one owner. Cross-component checks need explicit contracts. Critical status changes and audit recording require a reliability design.
- **Alternatives Rejected** — One owner for all identity data couples independent lifecycle rules. Event-only checks would allow stale decisions during issuance.

## ADR-004 · Delegate tenant support with an employee-only token exchange

- **Context** — Employee platform admins need tenant-local writes and attributable audit events. General OAuth clients also support token exchange.
- **Decision** — The employee portal backend requests a dedicated support exchange. Authorization verifies AdminPermissions and resolves the target's credentialless local support user through Identity. The ten-minute access token binds the local subject, opaque employee actor, target tenant, internal audience and support scope. It cannot be refreshed. ApiValidation validates the token through the shared access-token path, including expiration and the internal tenant operations audience. Administration uses the validated principal to require the support scope, opaque employee actor, matching target tenant and permission for the requested action. CreatedBy uses the local user ID. Authorization keeps global request history without raw tokens, and Tier 2 records the actual employee for each action.
- **Consequences** — Tenant records have local creator references. The token policy and API checks need independent tests, including denial through general exchange. Revocation of issued support tokens is deferred.
- **Alternatives Rejected** — In-process context alone does not follow the selected token exchange contract. Signing in as a customer user would obscure the actor and require a customer account.

## ADR-005 · Emit one official audit stream

- **Context** — Authentication, token and administrative events need consistent attribution and external search and export.
- **Decision** — Administration uses Audit solely to submit sanitized administrative events. Emit Tier 2 through OpenTelemetry with allow-listed opaque attributes. Use separate access and diagnostic categories for Tier 1 and Tier 3. Use traces and metrics for Tier 4. The observability platform stores the logs and is the only surface for authorized log viewing, search, and export across all three log streams.
- **Consequences** — Apply restricted access to Tier 1 and verify recoverable Tier 2 delivery. Correlate by timestamps and trace IDs. Tenant-scoped audit events carry the affected tenant; platform-wide events omit it.
- **Alternatives Rejected** — A product audit UI duplicates observability responsibilities. Mixing access details into Tier 2 violates its zero-PII boundary.

## Sources

- [Requirements](../requirements-analysis/requirements.md)
- [User stories](../user-stories/stories.md)
- [Team practices](../practices-discovery/team-practices.md)
- [Design decisions](domain-design-questions.md)
