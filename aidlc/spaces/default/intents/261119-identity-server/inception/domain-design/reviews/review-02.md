## Review

**Verdict:** NOT-READY
**Reviewer:** aidlc-architecture-reviewer-agent
**Date:** 2026-11-21T08:41:43Z
**Iteration:** 1
**Verdict Dictated:** no

### Findings

| ID | Severity | Location | Finding | Required action | Status |
|---|---|---|---|---|---|
| R-01 | Major | aidlc/spaces/default/intents/261119-identity-server/inception/domain-design/components.md > Tenant, Administration and ServiceOperations | FR4 and US5.1 require tenant provisioning, creation of the first tenant admin, and storage migration. Tenant owns the catalog but lists only discovery and routing. Administration names portal restrictions but leaves the provisioning workflow unowned, and ServiceOperations only verifies migrations. | Name the component coordinating provisioning and first-admin creation, the owner of tenant lifecycle and route changes, and the component that runs storage migrations. Identify which component resumes incomplete provisioning. | Resolved (reviewer) |
| R-02 | Major | aidlc/spaces/default/intents/261119-identity-server/inception/domain-design/components.md > Administration and AdminRoleGrant | FR26 includes client admins limited to assigned registrations, but the role grant records only a principal, role, tenant scope and permissions. It has no relationship to an authorized Application or other declared source of client assignment. The tenant management API scope is also absent from the Administration policy description. | Identify the owner of client assignments and link each scoped grant to the approved registration. State that tenant API operations require their applicable API scope in addition to role, tenant and resource authorization. | Unresolved |
| R-03 | Major | aidlc/spaces/default/intents/261119-identity-server/inception/domain-design/components.md > Authorization, Token, Grant and Session | FR24 and AC3.4.3 require the refresh tokens associated with a single session to be revoked. Token points to a grant and family, while Session points to the user. The catalogue does not record how to identify a session's token families without affecting another active session for the same user. Grant's UserId and ApplicationId also have no declared links to their owners. | Declare the session-to-token-family association and the grant references to Identity.User and ClientRegistry.Application. Show how session revocation targets its associated refresh tokens while independent sessions remain usable. | Resolved (reviewer) |
| R-04 | Major | aidlc/spaces/default/intents/261119-identity-server/inception/domain-design/components.md > Audit and its dependents | FR27 and AC5.5.1 require sign-in and administrative activity in the audit log. Administration and ServiceOperations use Audit, but the catalogue gives Identity and Authorization no producer path for sign-in or token lifecycle events. | Show which components emit auditable identity, authorization and administrative events and how Audit receives them. Keep the opaque-field rule on that boundary. | Resolved (reviewer) |
| R-05 | Minor | aidlc/spaces/default/intents/261119-identity-server/inception/domain-design/components.md > ApiValidation dependencies | FR20 and AC4.6.1 require offline JWT validation as well as opaque-token introspection. The generic synchronous Authorization dependency does not distinguish local signature checking from the live introspection call. | Identify local JWT verification using issuer keys and separate it from the opaque-token introspection dependency. | Resolved (reviewer) |
| R-06 | Major | aidlc/spaces/default/intents/261119-identity-server/inception/domain-design/components.md > Administration and ApiValidation | Administration consumes the exchanged token and ADR-004 says it authorizes against its claims. The dependency graph leaves the token-validation path unassigned even though ApiValidation owns validation and has no Administration caller. Implementers must guess whether the support handler receives validated claims or validates the token itself. | Declare how support requests reach a validated token principal before the Administration policy checks the actor, support scope, and matching tenant. Name the component responsible for expiry and internal audience validation. | New |
| R-07 | Major | aidlc/spaces/default/intents/261119-identity-server/inception/domain-design/components.md > AuditEvent | The event shape contains EventType, ObjectId and Outcome but omits the authentication method, safe reason code, and CRUD action and object type required by FR27 and AC5.5.3. The catalogue gives downstream design no canonical fields for those checks. | Add the missing event-specific attributes to the audit contract, with the applicable fields identified for authentication and administrative CRUD. | New |

> R-01 Reviewer note: Administration coordinates and resumes provisioning, Tenant owns lifecycle and routing, and ServiceOperations executes migration and requests the route update.

> R-02 Reviewer note: Tenant-wide client administration now matches FR26. The catalogue mentions an applicable API scope but leaves FR26’s explicit tenant-admin scope and the separate resource checks for ordinary tenant administration implicit. Record which checks apply to tenant-admin and client-admin calls so neither inherits the other's access.

> R-03 Reviewer note: Authorization links RefreshTokenFamily to its originating Session and limits session revocation to those families. Grant declares User and Application references.

> R-04 Reviewer note: Identity, ClientRegistry, Authorization and Administration have declared paths into Audit, whose output is the zero-PII Tier 2 stream.

> R-05 Reviewer note: ApiValidation checks JWTs locally using cached issuer keys and calls Authorization only for live opaque-token introspection.

### Validation Tool Results

| Tool | Result | Interpretation |
|---|---|---|
| Component dependency, entity-reference and story-mapping check | PASS | Ten components, 18 unique entity owners and 30 mapped stories. All checked forward dependencies have inverse entries, the graph is acyclic, and the declared entity references and mapping targets resolve. |

### Summary

The revised design assigns provisioning, refresh-token families and audit producers. It still needs explicit tenant management API checks, a validation path for delegated support tokens, and the Tier 2 event fields required by the approved stories.
