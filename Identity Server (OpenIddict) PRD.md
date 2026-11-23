# Identity Server (OpenIddict) — Product Requirements Document

Nov 18, 2026 · @Albert Antony · **Status:** Finalized

---

## 1. Overview

We will build a self-hosted OpenID Connect (OIDC) and OAuth 2.0 identity server on OpenIddict and ASP.NET Core, so every application signs users in and obtains tokens from one central authority. Product name: to be decided.

Without a central identity server, each application ships its own login, password storage, and session handling. That duplicates security-critical code, produces inconsistent policies (such as MFA and lockout), and leaves no single place to revoke a user's or client's access.

The server gives users single sign-on, gives developers standard flows that off-the-shelf libraries already support, and gives administrators one console and one audit trail. This document defines the features the server needs, architectural guardrails, known bottlenecks, and what is explicitly out of scope.

---

## 2. Goals, non-goals and success metrics

The server succeeds if our applications can migrate to it without custom auth code and without weakening security.

### Goals

- **Single sign-on (SSO)** across web, SPA, mobile, and API clients using standard OIDC and OAuth 2.0 flows.
- **Secure by default:** Authorization Code with PKCE for interactive clients, short-lived tokens, and rotating signing keys.
- **Self-service onboarding:** Administrators register new clients and configure tenant identity providers without a code change or redeploy.
- **Standards first:** Third-party OIDC/OAuth client libraries work with zero custom code, and federation with external identity providers is supported by design.
- **Operable:** Metrics, zero-PII audit logs, and zero-downtime key rotation from day one.

### Non-goals

- A full customer-identity suite with progressive profiling, marketing consent, or behavioral analytics.
- A SAML 2.0 identity provider, or any non-standard authentication protocol.
- **RBAC or fine-grained authorization:** The identity server does not manage application roles or permissions. It authenticates identity (`sub`, `email`, `tenant_id`) and releases coarse API scopes; consuming applications own and enforce their own roles and permissions.
- **Dynamic Client Registration (RFC 7591):** Self-service programmatic client registration is out of scope; all clients are registered explicitly by an administrator.
- **Cross-app logout broadcasts:** Front-channel and back-channel logout push notifications to client apps are omitted; apps rely on short-lived access tokens and refresh token revocation.
- **Custom vanity domains:** Tenants share a single issuer domain (`https://id.<domain>/`); per-tenant custom domains and wildcard subdomains are out of scope.
- Directory or HR-system sync.

### Success metrics (proposed targets)

| Metric | Proposed target |
| --- | --- |
| Token endpoint latency | p95 under 150 ms at expected peak load |
| Availability | 99.9% per month |
| Time to onboard a new client | Under 15 minutes, no deploy |
| Critical or high vulnerabilities open | None older than 14 days |
| Sign-in success rate for valid users | 99% or higher, excluding user errors |

---

## 3. Users, stakeholders and use cases

Six groups use or depend on the server, and the first four drive most requirements.

| Persona | What they need |
| --- | --- |
| End user | Sign in once across apps, use MFA, recover a lost password, see and revoke their sessions and consents |
| Application developer | Register a client via an admin, follow clear docs, use standard OIDC libraries, test against a non-production server |
| Administrator | Manage tenants, users, clients, and scopes; unlock accounts; review audit trails |
| Security and compliance | Enforced policies, zero-PII audit trail, key-rotation evidence, data-protection controls |
| Operations | Simple deployment, health checks, alerts, backup and restore, key rotation runbooks |
| API owner | Verify tokens offline against a single issuer and revoke access quickly when needed |

### Primary use cases

1. A user signs in to a server-rendered web app (Authorization Code with PKCE, confidential client).
2. A user signs in to a single-page or mobile app (Authorization Code with PKCE, public client).
3. A backend service calls an API with its own identity (Client Credentials).
4. An API validates a presented access token (by signature or introspection) and enforces tenant isolation using the `tenant_id` claim.
5. A user signs out in one app, ending the central SSO session and revoking associated refresh tokens.
6. A command-line tool or TV app signs a user in on a second device (Device Authorization).

---

## 4. Scope, assumptions and constraints

OpenIddict is a protocol framework, not a ready-made server, so we own the login UI, the multi-tenant user store, the admin tools, and the operations around it.

| OpenIddict provides | We build and run |
| --- | --- |
| Authorization, token, userinfo, introspection, revocation, logout, discovery, and JWKS endpoints | Identifier-first login, registration, consent, and error screens |
| Token creation, validation, signing, and encryption | Multi-tenant user store and account policy (ASP.NET Core Identity) |
| Base EF Core stores for applications, authorizations, scopes, and tokens | Tenant-scoped EF Core store overrides, admin portal, and management API |
| Client and validation libraries for ASP.NET Core | Tenant resolution middleware, MFA, dynamic external login, account recovery, email/SMS delivery |
| Event handlers to customize the request pipeline | Key management, zero-PII audit log, multi-DB token pruning, monitoring, and deployment |

### Assumptions

- Runtime is **.NET 10** (long-term support) on ASP.NET Core.
- Users live in ASP.NET Core Identity SQL Server databases managed by this service. External customer directories connect only through OIDC federation, where that system remains the identity provider.
- Multi-tenancy uses a **Hybrid Isolation Model** on Microsoft SQL Server via EF Core: standard tenants share a pooled database schema isolated by `TenantId`, while enterprise or regulated tenants run on dedicated single-tenant databases using the exact same schema.
- OpenIddict's open-source license is acceptable and community support is sufficient; there is no vendor support contract.
- Hosting is not yet decided; the server is built to run as stateless containers.

### Constraints

- Follow the OAuth 2.0 Security Best Current Practice (RFC 9700) and the direction of OAuth 2.1.
- Pin one OpenIddict major version at the start and upgrade deliberately. Verify each protocol feature in this document against that version's documentation before committing to it.
- All database access must flow through tenant-aware EF Core `DbContext` instances; raw SQL bypassing tenant filters is prohibited.

### First-party and third-party apps

- **First-party app:** Built and run by the organization that owns the tenant it signs users into. Trusted by default, so it can skip the consent screen and request broader scopes.
- **Third-party app:** Built by an external organization or partner asking users for access to their data. Not trusted by default: users see an explicit consent screen, allowed scopes are restricted, and an administrator must approve its registration.
- **Tenant relativity:** First-party status is strictly relative to the resolved tenant. A customer's own app is first-party within their tenant and third-party (or disallowed) for every other tenant.

---

## 5. Protocols, grant types and flows

The server supports the flows recommended by current security guidance and deliberately excludes retired flows.

| Flow or specification | Status | Used for |
| --- | --- | --- |
| Authorization Code with PKCE | Included | Web, SPA, and mobile sign-in |
| Client Credentials | Included | Service-to-service calls |
| Refresh tokens with rotation | Included | Long-lived sessions without long-lived access tokens |
| OpenID Connect discovery, JWKS, and UserInfo | Included | Client auto-configuration and profile claims |
| Token introspection (RFC 7662) and revocation (RFC 7009) | Included | Reference-token APIs and sign-out |
| RP-initiated logout | Included | Ending the central SSO session from an app |
| Device Authorization (RFC 8628) | Included | Command-line tools and TV apps |
| Pushed Authorization Requests (RFC 9126) | Included (opt-in per client) | Higher-assurance clients |
| Token exchange (RFC 8693) | Included (opt-in per client) | Service-to-service delegation |
| Sender-constrained tokens (DPoP or mTLS) | Included (opt-in per client) | Stolen-token resistance |
| Front-channel and back-channel logout | Not supported | Omitted; apps rely on 10-minute access tokens + refresh revocation |
| Dynamic Client Registration (RFC 7591) | Not supported | Omitted; all clients are admin-registered |
| Implicit and Resource Owner Password flows | Not supported | Retired by current security guidance |
| SAML 2.0 identity provider | Out of scope | Use an external SAML-to-OIDC bridge if ever required |

**Token format:** Default to short-lived signed JWT access tokens so APIs can validate them offline against the single issuer's JWKS. Offer reference (opaque) tokens per API when instant revocation matters more than avoiding an introspection network call.

---

## 6. Functional requirements: multi-tenancy, users and sign-in

### Multi-tenancy & Issuer

| ID | Requirement |
| --- | --- |
| TEN-1 | **Single Shared Issuer (`iss`):** All tenants authenticate through one base URL (`https://id.<domain>/`) and receive tokens signed under a single global issuer URI, embedding a mandatory `tenant_id` claim in every access and ID token. |
| TEN-2 | **Tenant Resolution at Sign-In:** Because all tenants share a single login host, resolve the active tenant via an explicit tenant hint (`acr_values` / query parameter) or an **identifier-first login screen** (user enters organization slug or email to discover their tenant and authentication method before entering credentials). |
| TEN-3 | **Hybrid Storage Isolation:** Support both **Pooled** (shared SQL Server database with `TenantId` column, EF Core Global Query Filters, and SQL Server Row-Level Security) and **Dedicated** (isolated SQL Server database per enterprise tenant) tiers without code changes. |
| TEN-4 | **Tenant Onboarding & Tier Promotion:** Provision new pooled tenants via API without downtime, and support migrating a tenant from the pooled database to a dedicated database (or regional database for data residency) via maintenance migration scripts. |

### Authentication

| ID | Requirement |
| --- | --- |
| AUTH-1 | Username/email and password sign-in scoped to the resolved tenant, with lockout after repeated failures. Password rules follow NIST SP 800-63B: minimum length, breached-password check, no forced composition rules. |
| AUTH-2 | Authenticator-app (TOTP) MFA with one-time recovery codes. Admins can require MFA per tenant or per client. |
| AUTH-3 | Passkeys (WebAuthn) as a passwordless option. |
| AUTH-4 | Step-up authentication: a client can request stronger or fresher authentication using `acr_values` and `max_age`. |
| AUTH-5 | External login with Google as the first provider, plus any custom OIDC provider, with account linking. |
| AUTH-6 | Per-organization enterprise federation (OIDC, and SAML through an external bridge) configured dynamically per tenant without redeployment. |
| AUTH-7 | Teams with their own user database connect it as an external OIDC provider. The server never reads or writes an external user database directly. |

### Accounts

| ID | Requirement |
| --- | --- |
| USR-1 | Self-service registration with email verification, switchable off per tenant for invite-only deployments. |
| USR-2 | Forgot-password and reset by email; email change requires confirmation from both addresses. |
| USR-3 | Self-service account page: edit profile, change password, manage MFA, and view active sessions. |
| USR-4 | Admins can create, disable, unlock, and delete users within their tenant and force a password reset. |
| USR-5 | Identity claims (`sub`, `email`, `name`, `tenant_id`) released to a client strictly according to its allowed OIDC scopes. Application roles and permissions are omitted and remain the responsibility of consuming applications. |
| USR-6 | Export and hard-erase a user's personal data from identity tables to comply with data-protection laws (GDPR and India's DPDP Act). |

### Consent, sessions and sign-out

| ID | Requirement |
| --- | --- |
| CON-1 | Consent screen for third-party clients; first-party clients can be marked to skip it. |
| CON-2 | Users can list and revoke the consents they have granted. |
| SES-1 | Single sign-on cookie session with configurable sliding and absolute lifetimes. |
| SES-2 | RP-initiated logout ends the central identity server session and revokes all associated refresh tokens. |
| SES-3 | Users can view and remotely revoke any of their active sessions/refresh tokens. |
| UX-1 | Branded, accessible login screens (WCAG 2.2 AA), English first and ready for translation. |
| UX-2 | Email and SMS delivered through a replaceable provider interface. |

---

## 7. Functional requirements: clients, scopes, tokens and administration

| ID | Requirement |
| --- | --- |
| CLI-1 | Register clients as confidential or public, scoped to a single tenant, with exact-match redirect URIs, post-logout URIs, allowed grant types, and allowed scopes. All clients are registered explicitly by an administrator. |
| CLI-2 | Client secrets stored hashed, with rotation that lets old and new secrets overlap. |
| CLI-3 | Client authentication with signed JWT assertions (`private_key_jwt`) instead of shared secrets. |
| SCO-1 | Define tenant-scoped API scopes and resources, and map each scope to the identity claims it releases. |
| SCO-2 | Per-client scope allow-list, with consent required or skipped per scope. |
| TOK-1 | Signed JWT access tokens using asymmetric keys (ES256 or RS256), with optional encryption (JWE). |
| TOK-2 | Proposed lifetimes: access and ID tokens **10 minutes**; refresh tokens **14 days sliding, 90 days absolute**, rotated on every use with replay detection that revokes the token family, incorporating a **short reuse grace window (10–15 seconds)** so concurrent refreshes across multiple open browser tabs do not trigger false-positive session revocations. |
| TOK-3 | A scheduled background job iterates across the pooled database and all dedicated tenant databases to prune expired tokens and authorizations. |
| TOK-4 | Reference (opaque) access tokens as a per-API option for instant revocation. |
| ADM-1 | Management REST API for tenants, clients, scopes, and users, protected by the server itself with dedicated platform-admin and tenant-admin scopes. Customers can also call tenant-scoped endpoints from their own applications. |
| ADM-2 | **Zero-PII Audit Log:** Searchable, exportable audit log of administrative changes and security events (sign-ins, MFA changes, secret rotations, token revocations). Records store only opaque identifiers (`TenantId`, internal `UserId` GUID, `ClientId`, event type, outcome, and timestamp) and **never store PII** (no emails, names, IP addresses, or user agents), ensuring audit immutability never conflicts with user erasure under GDPR/DPDP. |
| ADM-3 | Built-in admin web portal supporting both platform operators (tenant lifecycle) and tenant administrators (users, clients, scopes, external IdPs, and consents). |
| ADM-4 | Administrative portal roles are platform super admin, platform admin, tenant admin, and read-only support, scoped to the identity server. Tenant admins manage client registrations within their tenant through the portal or management API, subject to operation permissions. Management API calls for client registration require the `tenant-admin` scope. |
| ADM-5 | Multiple tenants on one server, each with isolated users, clients, and settings. The same email address and `ClientId` can exist independently across different tenants. |

---

## 8. Non-functional requirements

| Area | Requirement |
| --- | --- |
| Security | Conform to RFC 9700. PKCE mandatory on every authorization code flow. Exact redirect URI matching. HTTPS only with HSTS. Secure, SameSite cookies and CSRF protection on every form. Rate limiting and lockout on login and token endpoints. Secrets stored only in a vault. Target OWASP ASVS Level 2 and complete an independent penetration test before go-live. |
| Performance | Token endpoint p95 under 150 ms and interactive sign-in p95 under 500 ms (excluding time spent at external providers) at peak load. |
| Availability | 99.9% monthly. At least two stateless replicas across availability zones with no single point of failure. RPO 5 minutes, RTO 1 hour. |
| Scalability | Scale out horizontally by adding stateless replicas. Shared Data Protection key ring and shared Redis cache so any replica can serve any request. |
| Observability | Structured logs (scrubbed of PII), OpenTelemetry traces and metrics (tagged with `tenant.id`), health and readiness endpoints. Alerts on failed-sign-in spikes, token error rates, and signing-key expiry. |
| Privacy and compliance | Collect minimum personal data; enforce zero-PII audit logs. Defined retention for logs, tokens, and audit records. Data residency supported via dedicated regional tenant databases. Support GDPR and India DPDP Act data export and hard erasure. |
| Maintainability | Automated unit and integration tests for every flow. Run the OpenID Foundation conformance suite before launch. Dependency and container scanning in CI. |
| Accessibility | Login and self-service account screens meet WCAG 2.2 AA. |
| Capacity | Designed for **12 million users** and **1 million peak sign-ins per hour**. Sized initially for 10% of both: **1.2 million users** and **100,000 peak sign-ins per hour**. |

---

## 9. Architecture, tech stack and data model

One stateless ASP.NET Core application hosts the OpenIddict endpoints (`https://id.<domain>/`), the identifier-first login screens, the tenant-resolution pipeline, and the management API. Downstream APIs validate tokens against the single global JWKS endpoint and enforce data isolation using the `tenant_id` claim.

### Proposed stack

- **.NET 10**, ASP.NET Core, OpenIddict (server, client, and validation), and ASP.NET Core Identity.
- `Finbuckle.MultiTenant` (or custom `ITenantContext` + `DbContext` factory) for per-request tenant resolution and dynamic connection-string routing.
- **EF Core with Microsoft SQL Server** (one Catalog DB, one or more Pooled DBs, and N Dedicated Enterprise DBs).
- **Quartz.NET** for multi-database expired token pruning.
- **Redis** for tenant-catalog caching, client/scope metadata caching, rate limiting, and refresh-grace coordination.
- **OpenTelemetry** for logs, traces, and metrics.
- **Docker** images on Kubernetes or a managed container service.

### Core data model

#### 1. Control-Plane Database (`IdentityCatalogDb` — Single Global Instance)

| Entity | Holds | Managed by |
| --- | --- | --- |
| `Tenants` | `TenantId`, `Slug`, `DisplayName`, `IsolationTier` (`Pooled` / `Dedicated`), encrypted `ConnectionString`, `Region`, `Status` | Custom (Platform Admin) |
| `TenantPolicies` | Per-tenant overrides (MFA enforcement, password policy, token lifetimes, self-registration toggle) | Custom (Tenant Admin) |
| `EmailDomainMappings` | Optional domain-to-tenant routing hints (e.g., `acme.com` → `TenantId`) for identifier-first login discovery | Custom (Tenant Admin) |

#### 2. Data-Plane Databases (`IdentityDataDb` — Shared Pooled Instance & Dedicated Tenant Instances)

All entities below include a non-nullable `TenantId` column, EF Core global query filters, and SQL Server Row-Level Security (RLS) policies on pooled instances.

| Entity | Holds | Managed by |
| --- | --- | --- |
| `Users` & `UserLogins` | Credentials, profile claims, linked external logins, MFA secrets; unique constraints scoped to `(TenantId, NormalizedEmail)` and `(TenantId, NormalizedUserName)` | ASP.NET Core Identity (Custom Store) |
| `TenantIdentityProviders` | Per-tenant external OIDC IdP configurations (`ProviderId`, `AuthorityUrl`, `ClientId`, encrypted `ClientSecret`, claim mappings) | Custom (Tenant Admin) |
| `Applications` | `TenantId`, `ClientId` (unique per tenant), type, redirect URIs, permissions, hashed secret | OpenIddict (Custom EF Store) |
| `Scopes` | `TenantId`, scope names (unique per tenant), resources, display text | OpenIddict (Custom EF Store) |
| `Authorizations` | `TenantId`, which user granted which client which scopes | OpenIddict (Custom EF Store) |
| `Tokens` | `TenantId`, issued token status, expiry, and links to authorizations | OpenIddict (Custom EF Store) |
| `AuditEvents` | Zero-PII records: `TenantId`, `UserId` (GUID), `ClientId`, `EventType`, `Outcome`, `Timestamp`, non-PII metadata | Custom |

---

## 10. Deployment, operations and key management

The server ships as a stateless container with two or more replicas. Signing keys and tenant connection strings live in a vault, never in the image or repository.

- **Environments:** Development, staging, and production, built from the same container image. Configuration comes from environment variables and a secrets manager.
- **Database topology & migrations:**
  - Consists of the global `IdentityCatalogDb`, the shared `IdentityPooledDb`, and zero or more `IdentityDedicatedDb` instances.
  - EF Core migrations run as a separate release job before traffic shifts, never at application startup. The migration runner applies Code First migration bundles sequentially to `IdentityCatalogDb`, `IdentityPooledDb`, and every active `IdentityDedicatedDb` recorded in the catalog, verifying schema version parity and taking automated backups before applying changes.
  - Rollback reverts both the app version and database migrations across all updated databases, backed by continuous point-in-time restore.
- **Connection pooling:** Dedicated tenant connection strings enforce bounded `Max Pool Size` limits and Redis-backed tenant metadata caching so a burst of dedicated databases cannot exhaust SQL Server worker threads.
- **Signing and encryption keys:** Held in a key vault or HSM. Maintain at least two keys, publish a new key in the global JWKS endpoint (`https://id.<domain>/.well-known/jwks`) before signing with it, and retire the old key only after the last token it signed has expired. Proposed rotation every 90 days, with an alert 30 days before expiry.
- **Data Protection key ring:** Stored in shared persistent storage (e.g., Azure Key Vault + Blob Storage or Redis) so every replica can read session cookies and protected payloads.
- **Housekeeping:** A scheduled Quartz.NET job queries `IdentityCatalogDb` for all active database targets and prunes expired tokens and authorizations across both pooled and dedicated databases.
- **Runbooks:** Planned key rotation, emergency key rotation, leaked client secret, mass token revocation for a user or tenant, dedicated-tenant database provisioning, pooled-to-dedicated tenant migration, and database restore.

---

## 11. Risks, open questions, bottlenecks and decisions needed

### Decided

- **Database:** Microsoft SQL Server, accessed through EF Core, with ASP.NET Core Identity as the user store.
- **Multi-tenancy:** Hybrid isolation model — Pooled shared-schema database with `TenantId` + SQL Row-Level Security by default, with Dedicated database-per-tenant supported for enterprise and data-residency workloads.
- **Issuer strategy:** Single shared issuer URI (`https://id.<domain>/`) with a mandatory `tenant_id` claim in every token and identifier-first tenant discovery at login.
- **Authorization boundary:** RBAC and application permissions are omitted from the identity server and owned by consuming applications.
- **Clients:** First-party and third-party apps supported via explicit admin registration only (RFC 7591 Dynamic Client Registration omitted).
- **Scale:** Designed for 12 million users and 1 million peak sign-ins per hour; sized initially for 10% of both (1.2 million users and 100,000 peak sign-ins per hour).
- **Federation:** Google first, with dynamic per-tenant external OIDC providers supported.
- **Token default & concurrency:** Signed JWTs (10-minute access tokens, 14-day rotating refresh tokens) with a 10–15 second reuse grace window to prevent multi-tab race conditions from revoking valid sessions.
- **Logout:** Central SSO session termination + refresh token revocation (`SES-2`); front-channel and back-channel logout push notifications omitted.
- **Audit logs:** Strictly zero-PII audit events to guarantee compatibility with GDPR / DPDP Act user erasure.
- **Admin:** Built-in web portal plus a management API that customers can call from their own applications.

### Still open

- [ ] Hosting target, cloud provider, region, and data-residency rules (deferred).
- [ ] MVP vs. v2 phasing and OpenIddict major version lock (deferred).

### Known Bottlenecks (To Be Addressed in Technical Design)

These architectural bottlenecks were identified during PRD review and must be explicitly solved in the technical design document before implementation:

| Area | Bottleneck | Planned Direction for Technical Design |
| --- | --- | --- |
| **Token Storage Write Contention & Pruning** | At 100k–1M sign-ins/hour with 10-minute access tokens and rotating refresh tokens, `OpenIddictTokens` will sustain heavy `UPDATE`/`INSERT` throughput and rapid row growth, risking lock escalation during cleanup jobs (`TOK-3`). | Design SQL Server table partitioning (e.g., by `ExpirationDate`) so expired token cleanup uses fast partition truncation/switching rather than massive row-by-row `DELETE` locks. |
| **Client & Scope Read Contention** | Every `/connect/authorize` and `/connect/token` call validates client and scope metadata against SQL Server, creating redundant read pressure at peak load. | Wrap OpenIddict's application and scope stores in a distributed Redis cache layer with explicit invalidation on admin updates. |
| **Dynamic Runtime Federation (`AUTH-6`, `AUTH-7`)** | Standard ASP.NET Core and OpenIddict client handlers register external IdPs statically at startup, which would force code changes or redeploys when onboarding customer OIDC providers. | Store per-tenant IdP configurations in `TenantIdentityProviders` and resolve them dynamically at runtime via OpenIddict client pipeline events, paired with Just-In-Time (JIT) user provisioning. |
| **Password Verification CPU Saturation** | High-iteration PBKDF2/Argon2 password hashing is intentionally CPU-bound and can bottleneck container vCPUs during peak interactive login bursts. | Benchmark login throughput under target peak load during technical design and calibrate hashing parameters and horizontal autoscaling thresholds. |

### Risks

| Risk | Mitigation |
| --- | --- |
| A framework is not a product, so effort is larger than expected | Start from ASP.NET Core Identity templates; estimate admin portal, multi-tenant store overrides, and login screens explicitly |
| Downstream API fails to check `tenant_id` under single shared issuer | Provide a mandatory shared API validation SDK/middleware that enforces `tenant_id` extraction and tenant-context binding on every request |
| Cross-tenant data leak in pooled databases | Enforce `TenantId` via EF Core global query filters, composite unique indexes `(TenantId, ...)`, and SQL Server Row-Level Security (RLS) |
| Multi-database migration drift across dedicated tenant DBs | Run EF Core migration bundles via an automated release job iterating over `IdentityCatalogDb` with pre-migration backups and version parity checks |
| Security misconfiguration | Hardened defaults, configuration tests, OIDC conformance suite, independent penetration test before go-live |
| Signing-key leak or expired key causing an outage | Vault storage, rotation runbook, expiry alerts, rehearsed emergency rotation |
| Breaking changes between OpenIddict major versions | Pin versions, review release notes before upgrades, maintain integration tests for every flow |
| Server becomes a single point of failure | Multi-zone stateless replicas, client/API caching of discovery and JWKS, tested failover |
| Scope creep toward a full identity/authorization platform | Enforce the non-goals list; review every proposed addition against it |

---

## 12. Glossary

- **`acr_values`:** An OIDC request parameter an app uses to pass context hints (such as a target tenant slug) or request a level of sign-in (such as MFA).
- **Client:** An application registered with the server. A confidential client can keep a secret (e.g., a web server); a public client cannot (e.g., a SPA or mobile app).
- **CSRF:** Cross-site request forgery—a malicious site tricks a signed-in browser into sending an unintended request.
- **Data Protection key ring:** The set of keys ASP.NET Core uses to encrypt/sign session cookies and state parameters across replicas.
- **DPDP Act:** India's Digital Personal Data Protection Act, 2023, governing personal data collection, processing, and erasure.
- **DPoP:** Demonstrating Proof-of-Possession (RFC 9449)—binds a token to a cryptographic key held by the client.
- **ES256 / RS256:** Asymmetric token-signing algorithms (Elliptic Curve vs. RSA) allowing APIs to verify signatures using public keys from JWKS.
- **GDPR:** The European Union's General Data Protection Regulation.
- **HSTS:** HTTP Strict Transport Security—instructs browsers to communicate exclusively over HTTPS.
- **Identifier-first login:** A two-step sign-in UX where the user enters their email or organization slug first so the server can determine their tenant and route them to either a local password prompt or an external corporate SSO provider.
- **JWKS:** JSON Web Key Set—the public keys published at `/.well-known/jwks` so clients and APIs can verify token signatures.
- **JWT:** JSON Web Token—a signed, self-contained token format verifiable offline.
- **`max_age`:** An OIDC parameter specifying the maximum allowable age (in seconds) of a user's active authentication session before forcing re-authentication.
- **MFA:** Multi-factor authentication—verifying identity with two or more factors (e.g., password + TOTP code).
- **mTLS:** Mutual TLS—certificate-based client authentication and token binding.
- **NIST SP 800-63B:** US digital authentication guidelines governing modern password and MFA policies.
- **OIDC:** OpenID Connect—the identity layer built on top of OAuth 2.0 providing ID tokens and the UserInfo endpoint.
- **OWASP ASVS:** Application Security Verification Standard—a benchmark of web application security controls (Level 2 targets sensitive data).
- **p95:** 95th percentile latency—95% of requests complete faster than this threshold.
- **PKCE:** Proof Key for Code Exchange (RFC 7636)—protects authorization codes against interception.
- **`private_key_jwt`:** Client authentication using a JWT signed by the client's private key instead of a shared secret.
- **Reference token:** An opaque token string validated via server introspection rather than local JWT signature verification.
- **RFC 9700:** OAuth 2.0 Security Best Current Practice.
- **RP-initiated logout:** Standard OIDC flow allowing a relying party (app) to redirect the user to the identity server to terminate their SSO session.
- **RPO / RTO:** Recovery Point Objective (max tolerable data loss) and Recovery Time Objective (max tolerable downtime).
- **SPA:** Single-page application running in the browser.
- **TOTP:** Time-based one-time password generated by an authenticator app.
- **WCAG 2.2 AA:** Web Content Accessibility Guidelines conformance level AA.
- **WebAuthn:** The W3C standard powering phishing-resistant passkeys.
