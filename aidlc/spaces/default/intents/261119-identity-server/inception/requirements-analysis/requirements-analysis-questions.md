# Requirements Analysis Questions

Source: Identity Server (OpenIddict) PRD §§5–7, 11 and the approved Practices Discovery team-practices.md.

## Q1. What should the first end-to-end slice prove?

A. One configured tenant, one admin-registered test web client, and one seeded test user sign in locally using Authorization Code with PKCE. A sample API validates the JWT and checks tenant context (Suggested).
B. One configured tenant and one admin-registered service client obtain a token using Client Credentials. A sample API validates it and checks tenant context.
X. Other (please specify)

[Answer]: A. We can go ahead with your first slice.

## Q2. What should happen when an email domain cannot uniquely identify a tenant?

A. Ask for the organization slug without revealing whether the email is registered (Suggested).
B. Require an explicit tenant hint or organization slug for all sign-ins.
X. Other (please specify)

[Answer]: A. Yea lets go with app hint and then ask for their organization if it cant identify.

## Q3. Who should be able to self-register for the first release?

A. Keep accounts invite-only initially. Treat opt-in self-registration as a later delivery decision (Suggested).
B. Support per-tenant self-registration in the first release, disabled until the tenant enables it.
X. Other (please specify)

[Answer]: A. Ok cool we can go ahead with invite only accounts first.

## Q4. Which surfaces should support global and tenant-level management?

A. Restrict global tenant management to employees using the internal portal. Provide the management API for tenants integrating their own portals, including authorized client-admin operations.
X. Other (please specify)

[Answer]: A. yes, global tenant-management will only be through our portal by our employees. Management API access is for tenant who want to integrate their tenant management through their own portal. Client admins also need both portal and management API access, as confirmed during User Stories review.

**Current decision (Q9).** Tenant admins manage client registrations through both the tenant portal and management API. Global tenant management uses the internal employee portal.

## Q5. How do platform and tenant admins share tenant onboarding?

A. The initial platform super admin manages employee platform admins. Any platform admin can create a tenant and its first tenant admin in the internal portal and assist with user onboarding. The tenant's own admin handles routine user onboarding.
X. Other (please specify)

[Answer]: A. We don't have to track that. Any platform admin will have access to any tenants.

## Q6. How should client-admin access and logging work?

A. Client admins can edit all registrations within their own tenant. Tier 2 follows the zero-PII audit rule. Use OpenTelemetry Logs for request, audit and application events, and OpenTelemetry traces and metrics for observability.
X. Other (please specify)

[Answer]: A. Confirmed during Domain Design. Tenant boundaries still apply. Tier 2 excludes direct personal identifiers. Request access logs retain the requested IP and user agent under restricted access.

**Current decision (Q9).** Tenant admins with the required operation permissions can manage any client registration within their tenant. The logging decision above still applies.

## Q7. Where are logs searched and exported?

A. The identity server produces logs. Authorized users search or export them on the observability platform.
X. Other (please specify)

[Answer]: A. The product emits logs. Log viewing, search, and export belong to the observability platform.

## Q8. How should employee platform admins act in a customer tenant?

A. Use OAuth 2.0 Token Exchange for tenant-local Platform Support. Keep the employee identity for audit and record support-token requests centrally.
X. Other (please specify)

[Answer]: A. Bootstrap three platform super admins in the product tenant. Additional root accounts are provisioned outside the portal. Platform super admins create platform admins. Platform admins and tenant admins may add tenant admins within their respective permissions. Use a short-lived exchanged access token to represent the tenant-local support user and the employee actor. Keep a global request history without raw tokens. Support-token revocation is deferred.

## Q9. Should tenant administration and client registration management share one role?

A. Use tenant admin for both, with client registration management available through the tenant portal and management API.
B. Retain separate tenant admin and client admin roles.
X. Other (please specify)

[Answer]: A. Use tenant admin for both. This supersedes the separate client-admin role in Q4 and Q6. Tenant-scoped access and the audit decisions still apply. Decision recorded in message eb391376.
