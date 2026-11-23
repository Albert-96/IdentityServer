# Identity Server Requirements

## Intent analysis

Build a self-hosted OpenID Connect and OAuth 2.0 service on OpenIddict so applications share SSO, consistent sign-in controls and standards-based tokens. Administrators onboard clients and tenant identity providers without redeployment. The first increment proves browser sign-in and tenant-bound API access. Later increments deliver the remaining product scope.

## Functional requirements

### Tenant isolation

- **FR1** — Use one HTTPS issuer for all tenants. Verify that every access and ID token carries the resolved tenant’s `tenant_id`. (Source: TEN-1.)
- **FR2** — Resolve a valid app-provided tenant hint first. If it does not resolve a tenant, try the email domain. If the domain cannot identify exactly one tenant, ask for the organization slug without disclosing whether the email is registered. Verify tenant membership during sign-in. (Source: TEN-2, Q2.)
- **FR3** — Support pooled and dedicated SQL Server tenants without code changes. In both tiers, verify that tenants can independently use the same email and client ID and that reads and writes stay within the resolved tenant. For pooled storage, verify EF Core filters, SQL Server row-level security, and tenant-scoped uniqueness. For dedicated storage, verify each operation selects the resolved tenant’s database. (Source: TEN-3, ADM-5, PRD §§4, 9.)
- **FR4** — Allow an employee platform admin to provision a pooled tenant without downtime and create its first tenant admin through the internal portal. Verify a caller of the tenant-facing management API cannot provision a tenant. Verify maintenance migration to a dedicated or regional database. (Source: TEN-4 as updated by Q4–Q5.)

### Authentication and accounts

- **FR5** — Authenticate tenant-scoped local credentials. Verify lockout and NIST SP 800-63B-aligned password rules, including minimum length and breached-password checks without forced composition. (Source: AUTH-1.)
- **FR6** — Allow TOTP and one-time recovery codes. Verify tenant and client MFA requirements are enforced. (Source: AUTH-2.)
- **FR7** — Support passwordless WebAuthn sign-in with an enrolled passkey. (Source: AUTH-3.)
- **FR8** — Honor supported stronger or fresher authentication requests using acr_values and max_age. (Source: AUTH-4.)
- **FR9** — Support Google and per-tenant external OIDC, account linking and just-in-time provisioning. Verify a new provider can be configured without redeployment. Use an external bridge for SAML, and integrate external directories through OIDC. (Source: AUTH-5–7.)
- **FR10** — Allow invitation-based account onboarding in the first release and verify public self-registration is unavailable. Retain opt-in, email-verified self-registration as a later capability with tenant-level controls. (Source: USR-1, Q3.)
- **FR11** — Support email-based password reset, confirmation at both addresses for email changes, and self-service profile, password, MFA and active-session management. (Source: USR-2–3.)
- **FR12** — Allow tenant admins to create, disable, unlock and delete their tenant’s users and require password reset. (Source: USR-4.)
- **FR13** — Release identity claims only as allowed by client scopes, with the mandatory tenant claim preserved in access and ID tokens. Application roles and permissions stay with consuming applications. (Source: USR-5.)
- **FR14** — Verify personal data export and hard erasure across identity tables under applicable GDPR and India DPDP requirements. (Source: USR-6.)

### Protocols, clients and tokens

- **FR15** — Support web, SPA, mobile, service, and device clients through the flows below. (Source: PRD §5.)
  - **FR15.1** — First slice for a server-rendered web client. Given one configured tenant, one admin-registered confidential test client, and one seeded test user, demonstrate local browser sign-in with Authorization Code and mandatory PKCE. The sample API must accept a valid signed access token for the expected tenant and deny access when the expected tenant differs. (Source: PRD §§3, 5, Q1.)
  - **FR15.2** — Verify that an admin-registered public SPA can sign in with Authorization Code and mandatory PKCE. (Source: PRD §§3, 5.)
  - **FR15.3** — Verify that an admin-registered public mobile client can sign in with Authorization Code and mandatory PKCE. (Source: PRD §§3, 5.)
  - **FR15.4** — Verify that an admin-registered service client can obtain an access token under its own identity using Client Credentials. (Source: PRD §§3, 5.)
  - **FR15.5** — Verify that a CLI or TV client can complete Device Authorization after the user signs in on a second device. (Source: PRD §§3, 5.)
- **FR16** — Provide OIDC discovery, JWKS and UserInfo, token introspection and revocation. Verify opt-in PAR, token exchange, and sender-constrained tokens with DPoP or mTLS according to enabled client features. General client token exchange cannot issue employee support tokens or select a Platform Support subject. (Source: PRD §5.)
- **FR17** — Require explicit admin registration of tenant-scoped public and confidential clients with exact redirect and post-logout URIs and allowed grants and scopes. (Source: CLI-1.)
- **FR18** — Hash client secrets, support overlapping secret rotation, and verify signed JWT assertions for clients configured for private_key_jwt. (Source: CLI-2–3.)
- **FR19** — Manage tenant-scoped API scopes and resources, map scopes to claims and enforce each client’s scope allow-list and consent policy. (Source: SCO-1–2.)
- **FR20** — Default to asymmetric signed JWT access tokens, with ES256 or RS256 and optional JWE. Verify per-API opaque access tokens support introspection and immediate revocation. (Source: TOK-1, TOK-4.)
- **FR21** — Verify 10-minute default access and ID tokens, refresh rotation on each use, 14-day sliding and 90-day absolute refresh lifetime, and family revocation on replay outside the 10–15 second reuse grace window. (Source: TOK-2.)
- **FR22** — Verify scheduled pruning covers expired tokens and authorizations across pooled and dedicated databases. (Source: TOK-3.)
- **FR23** — Determine first-party status and consent policy from the client’s registration in the resolved tenant. Require consent for third-party clients and skip the prompt for first-party clients only where that tenant’s policy permits. Verify that when the same client ID is registered as exempt in one tenant and as third-party in another, users in the second tenant still see the required consent prompt. Let users list and revoke their grants. (Source: PRD §4, CON-1–2.)
- **FR24** — Verify configurable sliding and absolute SSO cookie lifetimes. RP-initiated logout ends the central session and revokes linked refresh tokens. Users can view and remotely revoke their own active sessions. (Source: SES-1–3.)
- **FR25** — Provide a shared API validation package or middleware that enforces tenant context binding. Verify a token from another tenant fails authorization even when the issuer and signature are valid. (Source: PRD §11.)

### Administration and experience

- **FR26** — Use FR29 for initial platform super admin bootstrap and additional root provisioning. Platform super admins manage employee platform admins through the internal portal. Verify ordinary platform admins cannot manage platform admin accounts. Through the internal portal, any platform admin can onboard and support any tenant without a tenant assignment, including creating its first tenant admin and helping invite or register its users. Verify global tenant-management actions are unavailable through the tenant-facing management REST API. A tenant admin employed by the tenant owns day-to-day user onboarding and can manage their own tenant’s users, clients, scopes, identity providers and consents within their permissions. Require the `tenant-admin` API scope and authorization for the target tenant for applicable tenant-admin calls. Use the tenant admin role for client registration management through both the portal and tenant-facing API. Verify that a tenant admin with the relevant permissions can manage any registration within their own tenant and that API calls without the required scope or against another tenant are denied. Preserve read-only support in the portal. Verify cross-tenant access is denied for tenant roles. (Source: ADM-1, ADM-3–4 as updated by Q4–Q6 and the role consolidation decision in Q9.)
- **FR27** — Emit Tier 2 events as the official zero-PII audit stream through OpenTelemetry. Search and export are provided by the observability platform, outside the identity server’s product UI and management API. Include sign-ins, MFA changes, client secret rotations, token revocations and administrative CRUD. Verify the receiving observability platform protects accepted records from edits. Verify interrupted delivery is retried or surfaced for recovery without silent loss. Emit each audit event once. Record only opaque actor, tenant and object identifiers when available, authentication method or CRUD action, object type, outcome and safe reason code, event timestamp and OpenTelemetry trace ID. For an unknown attempted identity, omit the user identifier. Exclude raw usernames, emails, names, IP addresses, user agents and credentials. (Source: ADM-2, Q6–Q7.)
- **FR28** — Provide branded English sign-in screens ready for translation. Verify email and SMS are delivered through replaceable provider interfaces. (Source: UX-1–2.)

- **FR29** — Bootstrap the product-company tenant and three named platform super admins. Only a platform super admin can create or configure employee platform admins through the internal portal. Provision additional root accounts through a restricted database maintenance procedure outside the portal. A platform admin can create a tenant and its initial human tenant admin. Tenant admins can add other tenant admins and manage applications and users in their own tenant. Platform admins can add or edit tenant admins after provisioning through the employee portal. (Source: Q8.)
- **FR30** — Provision one credentialless Platform Support user per tenant. Only an authorized platform admin using the authenticated internal employee portal client may obtain a delegated support access token via OAuth 2.0 Token Exchange. Verify requests from other OAuth clients or callers without the platform admin role are denied. Verify the authenticated employee’s platform permissions, resolve the target tenant and its local support user server-side, and issue a support access token that expires 10 minutes after issuance, with no refresh token. Set the subject to the local support user, the actor to the opaque employee ID, and bind the token to the target tenant, internal tenant operations audience and support scope. Verify tenant operations distinguish support tokens from ordinary tenant-admin access and deny use outside the approved tenant, audience and permissions. Store only the local support user ID in tenant records such as CreatedBy. Record support-token requests centrally with opaque actor ID, target tenant, time and outcome, and retain issuance metadata without raw tokens. Tier 2 audit attributes each support action to the employee and target tenant. Platform-wide events omit an inapplicable target tenant ID. Support-token revocation is outside the initial scope. (Source: Q8.)

## Non-functional requirements

- **NFR1** — **Security.** Verify RFC 9700 controls, mandatory PKCE, exact redirect matching, HTTPS/HSTS, secure SameSite cookies, form CSRF protection, login and token rate limiting, and applicable lockout. Store secrets in a vault. Target ASVS Level 2 and complete independent penetration testing before go-live. (Source: PRD §§2, 8–11 and approved team practices where applicable.)
- **NFR2** — **Performance.** Measure p95 token endpoint latency below 150 ms and interactive sign-in below 500 ms at expected peak, excluding delay at external providers. (Source: PRD §§2, 8–11 and approved team practices where applicable.)
- **NFR3** — **Capacity and availability.** Size initially for 1.2 million users and 100,000 peak sign-ins/hour. Design for 12 million and 1 million/hour. Verify 99.9% monthly availability target, at least two stateless replicas across zones without single points of failure, RPO 5 minutes and RTO 1 hour. (Source: PRD §§2, 8–11 and approved team practices where applicable.)
- **NFR4** — **Scale and continuity.** Verify any replica can read an existing session with shared Data Protection keys and Redis. Exercise publish-before-use JWKS rotation with overlapping keys through last-token expiry. Proposed cadence is 90 days with alerts 30 days before expiry. (Source: PRD §§2, 8–11 and approved team practices where applicable.)
- **NFR5** — **Observability.** Use OpenTelemetry Logs for three distinct event streams, emitting each record once. Tier 1 records host, path and query with sensitive values redacted, client IP, user agent, HTTP method and status, and request and response sizes where measurable. Restrict access and retention for Tier 1. Verify exported records contain no sensitive URL values using tests with secrets in both paths and queries, including encoded values. Use route templates or redacted segments for sensitive paths and omit query values unless explicitly safe. Tier 2 follows FR27. Tier 3 records application failures, integration errors, job outcomes and abuse signals with sensitive data excluded. Require timestamps and trace IDs on all three streams, including activity context for jobs. Tier 4 uses OpenTelemetry traces and metrics, with trace correlation through supported exemplars and no trace ID metric labels. Verify health and readiness endpoints and alerts for failed sign-ins, token errors and key expiry. (Source: PRD §§8–11, Q6.)
- **NFR6** — **Privacy.** Verify data minimization, documented retention for logs, tokens and audits, and regional dedicated database placement when required. (Source: PRD §§2, 8–11 and approved team practices where applicable.)
- **NFR7** — **Verification and maintainability.** Verify unit and integration tests for every supported flow, OpenID conformance before launch, and dependency and container scanning in CI. Implement each testable layer before writing and running its tests. Check C# style in CI with .NET analyzers. (Source: PRD §§2, 8–11 and approved team practices where applicable.)
- **NFR8** — **Accessibility.** Verify login and account self-service screens against WCAG 2.2 AA. (Source: PRD §§2, 8–11 and approved team practices where applicable.)
- **NFR9** — **Release readiness.** Verify one image works across development, staging and production using environment configuration and vault secrets. Verify the separate migration job backs up and checks catalog, pooled and active dedicated databases, and test rollback and recovery. Document PRD §10 runbooks. Deployment is on hold pending the team’s release promotion decision. (Source: PRD §§2, 8–11 and approved team practices where applicable.)
- **NFR10** — **Product success targets.** Validate the proposed targets of client onboarding in under 15 minutes without deploy, valid sign-in success at least 99% excluding user errors, and no critical or high vulnerabilities open beyond 14 days. (Source: PRD §§2, 8–11 and approved team practices where applicable.)

## Constraints

- Use .NET 10, ASP.NET Core, OpenIddict, ASP.NET Core Identity, EF Core and SQL Server. Preserve the shared issuer and catalog, pooled and dedicated storage boundaries.
- Route database access through tenant-aware EF Core contexts. Prohibit raw SQL that bypasses tenant filters. (Source: PRD §4.)
- Use short-lived branches squash-merged into main. Verify a thin first slice, then implement in thin increments. Hold deployment until release promotion practices are decided.
- Address token-store write contention and pruning, client and scope metadata caching and invalidation, runtime federation and password hashing throughput in technical design before implementing the affected capabilities.

## Out of scope

- Application RBAC and fine-grained permissions, dynamic client registration, implicit and password grants, SAML identity provider, push logout broadcasts, tenant vanity domains, directory/HR sync, and marketing or behavioral analytics.

## Assumptions & Open Questions

- Hosting, provider, region, residency rules, exact OpenIddict major version, and remaining release phasing are deferred per PRD §11. The first slice and first-release onboarding decisions are recorded above.
- Technical design must clarify safe refresh grace behavior, benchmark workload profiles and measurable retention periods. Confirm claim semantics for flows without an end user, and which sender-constraining mechanism to implement.
- Validate privacy and retention treatment for opaque identifiers with the applicable data protection stakeholders. Validate detailed invite, membership, and tenant-hint handling in design.

## Sources

- [Identity Server (OpenIddict) PRD](../../../../../../../Identity%20Server%20(OpenIddict)%20PRD.md), §§1–11. Requirement IDs above cite the PRD’s own IDs or sections.
- [Approved team practices](../practices-discovery/team-practices.md) covers the first slice, test ordering, CI style checks, and deployment hold.
- [Requirements Analysis questions](requirements-analysis-questions.md) records the first-slice, tenant lookup and registration decisions.
