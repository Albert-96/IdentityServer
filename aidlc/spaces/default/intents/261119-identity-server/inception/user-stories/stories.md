# Identity Server User Stories

The first workflow is the approved thin slice. Later workflows describe the remaining product scope. Delivery Planning will set the release boundary.

## Implementation status

| Stories | Status | Remaining verification |
|---|---|---|
| US2.4, US5.1–US5.4, US5.6–US5.7 | Implemented through U4 | Assembled release verification remains in U6. |
| US6.1 | Implemented and locally verified | U5 integration tests passed for pooled and dedicated tenant pruning. |
| US5.5, US6.3 | U5 implementation locally verified | External log access and immutability, backup and restore rehearsal, and release evidence remain open. |
| US3.5, US6.2, US6.4 | Release verification pending | U6 owns the remaining integrated checks and release evidence. |
| US3.2 | Deferred | Later release. |

The U5 checkpoint passed. The U5 advisory review still records an open telemetry health behavior finding. See the [story-to-unit map](../units-generation/unit-of-work-story-map.md) and [U5 review](../../construction/u5-migration-and-observability/code-generation/reviews/review-01.md).

## Sources

- [Approved requirements](../requirements-analysis/requirements.md)
- [Approved team practices](../practices-discovery/team-practices.md)
- [Story planning decisions](user-stories-questions.md)

## First browser sign-in

### US1.1 · Register a test web client

As an application developer, I want to register a test web client, so that I can start sign-in for the configured tenant.

- **Priority** — Must Have for the first slice.
- **Dependencies** — Configured tenant and authorized test administrator.
- **Requirements** — FR17, FR1.
- **AC1.1.1** — Given a configured tenant and an authorized admin, when the confidential test client is registered, then its exact callback and allowed grant and scopes are bound to that tenant.

### US1.2 · Sign in to the test web app

As an end user, I want to sign in to the test web app, so that I can access the app through the shared issuer.

- **Priority** — Must Have for the first slice.
- **Dependencies** — US1.1.
- **Requirements** — FR15.1, FR5, NFR1.
- **AC1.2.1** — Given a seeded user and the registered confidential client, when the user completes local sign-in with Authorization Code and PKCE, then the client receives tokens from the shared issuer carrying the tenant ID. An invalid PKCE verifier yields no tokens.

### US1.3 · Validate the signed access token and tenant

As an api owner, I want to validate the signed access token and tenant, so that I can protect the sample API.

- **Priority** — Must Have for the first slice.
- **Dependencies** — US1.2.
- **Requirements** — FR15.1, FR1, FR25.
- **AC1.3.1** — Given the issuer’s signing keys and an expected tenant, when the sample API receives a valid signed access token for that tenant, then it grants the authorized request. When the same token is presented in a different tenant context, then it denies the request.

## Tenant discovery and sign-in

### US2.1 · Reach the right organization’s sign-in

As an end user, I want to reach the right organization’s sign-in, so that I can authenticate against my own tenant.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — An unresolved sign-in request and configured tenant discovery.
- **Requirements** — FR2.
- **AC2.1.1** — Given an unresolved sign-in request, when a valid app hint selects a tenant, then sign-in uses it. Otherwise it checks the email domain and asks for the organization slug if the domain does not uniquely identify a tenant, without revealing account existence.
- **AC2.1.2** — Given a selected tenant, when the authenticated user has no membership in it, then the service issues neither a session nor tokens for that tenant.

### US2.2 · Sign in using my tenant’s password policy

As an end user, I want to sign in using my tenant’s password policy, so that I can use local credentials securely.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR5, NFR1.
- **AC2.2.1** — Given a resolved tenant, when I use local sign-in, then credentials are checked in that tenant and repeated failures trigger lockout. When I set a password, then minimum length and breached-password rules apply without forced character composition.

### US2.3 · Use MFA, recovery codes, passkeys, and step-up sign-in

As an end user, I want to use MFA, recovery codes, passkeys, and step-up sign-in, so that I can meet the client’s authentication policy.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR6, FR7, FR8.
- **AC2.3.1** — Given a tenant or client requires MFA and the user has enrolled TOTP, when they present a valid authenticator code, then MFA succeeds. An invalid code does not satisfy MFA.
- **AC2.3.2** — Given an unused recovery code, when it is submitted for MFA, then it succeeds once and is rejected on reuse.
- **AC2.3.3** — Given an enrolled passkey, when the user completes the WebAuthn challenge, then they sign in without entering a password.
- **AC2.3.4** — Given a client requests stronger authentication, when the current session does not meet that level, then the user must complete the required authentication before proceeding.
- **AC2.3.5** — Given a client sets max_age and the session is older than that limit, when sign-in is requested, then the user must authenticate again.

### US2.4 · Configure an external identity provider

As a tenant admin, I want to configure an external identity provider, so that users can sign in with their organization’s identity.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR9.
- **AC2.4.1** — Given tenant admin access, when I configure Google or another OIDC provider, then users can sign in and link or provision accounts without a deployment. SAML providers connect through an external bridge, and external directories connect by OIDC.

### US2.5 · Use accessible localized-ready sign-in screens

As an end user, I want to use accessible localized-ready sign-in screens, so that I can complete sign-in and manage my account.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR28, NFR8.
- **AC2.5.1** — Given an English sign-in or account screen, when it is evaluated against WCAG 2.2 AA, then it passes the relevant criteria. When a message is sent, then the configured replaceable email or SMS provider delivers it.

## Accounts, consent and sessions

### US3.1 · Activate an invited account

As an end user, I want to activate an invited account, so that I can join the correct tenant.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR10.
- **AC3.1.1** — Given a valid invitation for my tenant, when I redeem it, then it permits onboarding in that tenant. Given the first release, when I try public self-registration, then it is unavailable.

### US3.2 · Self-register when my tenant enables it

As an end user, I want to self-register when my tenant enables it, so that I can join without an invitation in a later release.

- **Priority** — Could Have in a later release.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR10.
- **AC3.2.1** — Given a later release with tenant opt-in enabled, when I register and verify my email, then onboarding succeeds. When the tenant setting is disabled, then public registration is unavailable.

### US3.3 · Recover and manage my account

As an end user, I want to recover and manage my account, so that I can maintain access and control my profile.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR11.
- **AC3.3.1** — Given my account, when I reset my password, then the service uses email verification. When I change my email, then both addresses must confirm. When signed in, then I can manage my profile, password, MFA, and sessions.

### US3.4 · Control consent and sessions

As an end user, I want to control consent and sessions, so that I can limit continued access.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR23, FR24.
- **AC3.4.1** — Given two tenants share a client ID, when only one tenant has granted a first-party exemption, then the other still shows consent where required.
- **AC3.4.2** — Given a user has consent grants, when they list and revoke a grant, then the list reflects the revocation and refresh under that grant is denied.
- **AC3.4.3** — Given a user has active sessions, when they list and revoke one remotely, then that session ends and its refresh tokens are rejected. RP-initiated logout ends the central session and revokes its associated refresh tokens.
- **AC3.4.4** — Given a revoked grant or session, when an API validates an otherwise-valid JWT offline, then the JWT can remain usable until expiry. When an API introspects a revoked opaque token, then it is inactive. Client apps receive no logout push notifications.
- **AC3.4.5** — Given configured sliding and absolute SSO lifetimes, when eligible activity occurs before expiry, then the cookie renews within the absolute limit. When either the idle window or absolute limit expires, then the user must sign in again.

### US3.5 · Handle personal-data requests

As a security and compliance staff, I want to handle personal-data requests, so that I can meet applicable privacy obligations.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR14, NFR6.
- **AC3.5.1** — Given a verified and authorized request, when the export or erasure completes, then it covers the subject’s identity data and enforces data minimization and the applicable retention policy.

## Client integration and tokens

### US4.1 · Integrate a public SPA

As an application developer, I want to integrate a public SPA, so that my browser app can sign users in.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — US1.2 and client configuration.
- **Requirements** — FR15.2.
- **AC4.1.1** — Given a registered public SPA, when a valid Authorization Code with PKCE flow completes, then the SPA receives the authorized tokens.

### US4.2 · Integrate a public mobile app

As an application developer, I want to integrate a public mobile app, so that mobile users can sign in.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — US1.2 and client configuration.
- **Requirements** — FR15.3.
- **AC4.2.1** — Given a registered public mobile client, when a valid Authorization Code with PKCE flow completes, then the mobile app receives the authorized tokens.

### US4.3 · Authenticate a service client

As an application developer, I want to authenticate a service client, so that my service can call an API under its own identity.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — US1.2 and client configuration.
- **Requirements** — FR15.4.
- **AC4.3.1** — Given a registered service client, when valid Client Credentials are presented, then a token is issued for that client and its allowed scopes.

### US4.4 · Enable sign-in for devices

As an application developer, I want to enable sign-in for devices, so that CLI and TV users can authenticate on a second device.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — US1.2 and client configuration.
- **Requirements** — FR15.5.
- **AC4.4.1** — Given a configured device client, when a user completes verification on another device, then the client can complete Device Authorization.

### US4.5 · Discover standard endpoints and select higher-assurance options

As an application developer, I want to discover standard endpoints and select higher-assurance options, so that I can integrate through standard libraries.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — US1.2 and client configuration.
- **Requirements** — FR16, FR18.
- **AC4.5.1** — Given discovery metadata, when the client uses JWKS or UserInfo, then it can use the advertised endpoints. When configured, signed assertions, PAR, token exchange, or sender-constrained tokens follow the enabled policy. Shared secrets are hashed and rotation permits configured overlap.

### US4.6 · Apply resource, claim and token policies

As an api owner, I want to apply resource, claim and token policies, so that I can enforce the permissions and revocation model my API needs.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — US1.2 and client configuration.
- **Requirements** — FR13, FR19, FR20, FR21, FR25.
- **AC4.6.1** — Given a client and API scope policy, when a token is issued, then it exposes allowed identity claims and the required tenant ID. Signed JWTs validate offline, optional JWE follows policy, and opaque tokens support introspection and immediate revocation. Refresh tests verify rotation, default lifetimes, concurrent use within the grace window, and family revocation on replay outside it.

## Administration and isolation

### US5.1 · Provision tenants and move storage tiers

As a platform operator, I want to provision tenants and move storage tiers, so that I can onboard and isolate organizations.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — An authorized employee platform admin and proposed tenant details for provisioning. Support and migration require an existing tenant.
- **Requirements** — FR3, FR4, FR26.
- **AC5.1.1** — Given proposed details for a tenant that does not yet exist, when an authorized employee platform admin submits the provisioning request through the internal portal, then the pooled tenant and its first tenant admin are created without downtime or a prior tenant assignment. Attempts to create a tenant without platform admin authorization or through the tenant-facing API are denied.
- **AC5.1.2** — Given a platform admin in the internal portal, when a tenant needs support, then the platform admin can help invite or register users for that tenant.
- **AC5.1.3** — Given pooled and dedicated tenants with matching user and client identifiers, when authorized operations run, then tenant data remains isolated. When maintenance migration runs, then the tenant moves to its designated database.
- **AC5.1.4** — Given an existing tenant, when a caller attempts to edit the tenant record, suspend or reactivate it, or initiate a storage-tier migration through the tenant-facing API, then the action is denied and tenant state remains unchanged.

### US5.2 · Manage users in my organization

As a tenant admin, I want to manage users in my organization, so that I can handle account support without crossing tenant boundaries.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR12, FR26.
- **AC5.2.1** — Given a tenant admin in their portal, when they invite users or create, disable, unlock, delete, or require password reset for an account, then only their tenant’s accounts are affected.
- **AC5.2.2** — Given a tenant admin using the management API with the tenant-admin scope and access to the target tenant, when they manage users, clients, scopes, identity providers, or consents, then authorized operations succeed. Requests without the required scope or targeting another tenant are denied.
- **AC5.2.3** — Given a tenant admin signed in to their tenant portal, when they view or manage client registrations, scopes, identity providers, or consents, then each operation succeeds only within their role and tenant. Attempts against another tenant are denied without changing its records.

### US5.3 · Manage client registrations within my tenant

As a tenant admin, I want to manage client registrations within my tenant through the portal or management API, so that I can maintain integrations.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR17, FR19, FR26.
- **AC5.3.1** — Given a tenant admin with permission for the registration operation, when they manage any client registration within their tenant through the portal or tenant-facing API, then the operation succeeds without a per-client assignment when the configuration satisfies the exact redirect URI, allowed grant, and allowed scope rules. Deny requests that target another tenant, lack the operation permission, or call the management API without the `tenant-admin` scope.

### US5.4 · Inspect authorized records

As a read-only support, I want to inspect authorized records, so that I can investigate issues without changing accounts.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Resolved tenant and applicable approved role.
- **Requirements** — FR26.
- **AC5.4.1** — Given read-only support in the portal, when they view an in-scope record, then permitted details are shown. Attempts to create, update, or delete records are denied.

### US5.5 · Review audit events in the observability platform

As a member of security or compliance staff, I want the identity server to emit audit events to the observability platform, so that I can review and export administrative and security activity there.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — An audit event source and authorized observability access. Resolve a target tenant for tenant-scoped events.
- **Requirements** — FR27.
- **AC5.5.1** — Given sign-ins, MFA changes, client secret rotations, token revocations and administrative CRUD, when the identity server emits the official Tier 2 audit events via OpenTelemetry, then an authorized investigator can search and export them in the observability platform. Verify records include permitted opaque identifiers, event type, outcome, timestamp and trace ID, and exclude usernames, emails, names, IP addresses, user agents and credentials. The product portal and management API do not expose log viewing, search or export.
- **AC5.5.2** — Given a Tier 2 audit record accepted by the observability platform, when an edit is attempted there, then it is denied. Given an interrupted delivery, when delivery resumes or the failure is surfaced, then the audit record can be recovered without silent loss.
- **AC5.5.3** — Given representative authentication and administrative CRUD events, when Tier 2 records are read, then authentication records include the method, outcome and safe reason code, and CRUD records include the opaque actor, action, object type and opaque object ID, outcome and the affected tenant ID for tenant-scoped actions. Platform-wide actions omit the target tenant ID. Both include timestamp and trace ID. For an unknown sign-in identity, omit the user identifier and raw login input.
- **AC5.5.4** — Given a platform-wide action such as creating a platform admin, when Tier 2 records it, then the event has platform scope and no target tenant ID. A support action for a tenant includes the affected tenant ID and the actual employee's opaque actor ID.

### US5.6 · Manage employee platform admins

As a platform super admin, I want to manage employee platform admin accounts, so that authorized staff can onboard and support tenants.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Initial platform super admin account and internal portal.
- **Requirements** — FR26.
- **AC5.6.1** — Given the initial platform super admin in the internal portal, when they add, edit, or configure a platform admin account for an employee, then the change is saved. An ordinary platform admin attempting the same operation is denied.
- **AC5.6.2** — Given initial setup, verify the product tenant has three named platform super admins. Additional root provisioning is available only through the restricted maintenance procedure outside the portal.
- **AC5.6.3** — Given an existing tenant, verify a platform admin can add or edit its tenant admins through the internal portal and a tenant admin can add another tenant admin within their own tenant. Deny a tenant admin's attempt to do so in another tenant.

### US5.7 · Use delegated tenant support access

As a platform admin, I want to act through the target tenant’s Platform Support account, so that I can help its admins and leave an attributable record.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — US5.1, US5.6 and the target tenant’s provisioned Platform Support account.
- **Requirements** — FR30.
- **AC5.7.1** — Given an authorized platform admin using the internal employee portal, when the portal requests a support token through OAuth token exchange, then the token identifies the local support user as subject and the employee as opaque actor, and is bound to the target tenant, internal audience and support scope. It expires after 10 minutes, with no refresh token.
- **AC5.7.2** — Given a general OAuth client or a caller without platform-admin permission, when they request a support token, then issuance is denied. When a support token is expired or used for another tenant, audience or unauthorized action, then access is denied.
- **AC5.7.3** — Given a valid support operation that creates a tenant record, when it completes, then CreatedBy contains the local support user ID. Verify that the global request history records the employee, target tenant, timestamp and outcome without raw tokens, and the Tier 2 event attributes the action to the employee and target tenant.
- **AC5.7.4** — Given a new tenant, when provisioning completes or resumes after a partial failure, then exactly one credentialless Platform Support user exists within that tenant. Retrying provisioning preserves that user without creating a duplicate.
- **AC5.7.5** — Given an ordinary tenant-admin token for the target tenant, verify authorized tenant-admin operations succeed and support-only authorization is denied. Given a delegated employee support token, verify a permitted support operation succeeds only with the support scope, an opaque employee actor claim and the correct tenant and audience. Deny tokens missing either the support scope or the actor claim on the support path.

## Operational verification

### US6.1 · Prune expired identity records

As a platform operator, I want to prune expired identity records, so that I can manage storage across all tenants.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Relevant workflow and a test environment.
- **Requirements** — FR22.
- **AC6.1.1** — Given expired tokens and authorizations in pooled and active dedicated databases, when scheduled pruning runs, then it processes all active targets and retains unexpired records.

### US6.2 · Verify performance, failover, and key rotation

As a platform operator, I want to verify performance, failover, and key rotation, so that I can operate the service within its targets.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Relevant workflow and a test environment.
- **Requirements** — NFR2, NFR3, NFR4.
- **AC6.2.1** — Given the defined workload, when peak sign-in, replica failover and key rotation are exercised, then the approved latency and capacity targets are measured, availability and recovery targets are checked, sessions survive replica changes, and old signing keys remain published until their tokens expire.

### US6.3 · Observe and rehearse release readiness

As a platform operator, I want to observe and rehearse release readiness, so that I can diagnose incidents and prepare safe releases.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Relevant workflow and a test environment.
- **Requirements** — NFR5, NFR9.
- **AC6.3.1** — Given a test environment, when I trigger sign-in failures or token errors, then alerts and sanitized diagnostic telemetry are available. Migration and rollback rehearsals verify database backups and version parity. Deployment stays on hold pending the release promotion decision.
- **AC6.3.2** — Given requests with sensitive values in URL paths and queries, including encoded values, when Tier 1 records are exported, then those values are absent. Request records include the expected request metadata, timestamp and trace ID and are accessible only to authorized operators under the retention policy.
- **AC6.3.3** — Given a traced request or background job, when it emits access, audit or diagnostic events, then each applicable record is emitted once through OpenTelemetry Logs and correlates to its originating activity by trace ID and timestamp. Verify Tier 4 traces and metrics are available and trace IDs are absent from metric labels.
- **AC6.3.4** — Given representative business-rule failures, integration errors, job outcomes and abuse signals, when each occurs, then it emits a sanitized Tier 3 diagnostic event with timestamp, trace ID, safe event classification and outcome. Verify that personal data, credentials and sensitive payload values are absent.
- **AC6.3.5** — Given a request with client IP and user agent, when its telemetry is exported, then those fields appear only in restricted Tier 1 records. An investigator with explicit Tier 1 clearance can correlate the request with other records by trace ID and timestamp. An investigator without clearance cannot retrieve Tier 1 data through that correlation.

### US6.4 · Verify launch and quality checks

As a security and compliance staff, I want to verify launch and quality checks, so that I can assess readiness against agreed targets.

- **Priority** — Must Have for the approved product scope.
- **Dependencies** — Relevant workflow and a test environment.
- **Requirements** — NFR1, NFR7, NFR10.
- **AC6.4.1** — Given a release candidate, when readiness is assessed, then tests cover supported flows, CI runs analyzers and scans, and conformance and independent security checks are recorded before launch. Measure client onboarding time, valid sign-in success, and vulnerability aging against the proposed targets.

## INVEST notes

The first slice gives each actor a visible outcome and a check. Broader stories can be split along their acceptance scenarios in Delivery Planning. Dependencies and stable IDs keep those splits traceable.
