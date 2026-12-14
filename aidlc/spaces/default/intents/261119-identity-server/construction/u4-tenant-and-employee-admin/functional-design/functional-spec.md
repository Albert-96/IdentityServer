# U4 Functional Design

## Provision tenants and move storage

Apply BR1.1–BR1.3. The employee portal submits an authorized operation, reserves the tenant slug, prepares the pooled tenant, and creates the initial admin and support user. The tenant becomes reachable only after readiness is verified. Support staff with the appropriate platform role can use the internal portal to assist with invitations or onboarding. Provisioning retries reconcile existing records by operation and tenant ID. A storage move uses a maintenance window, denies writes during copy and validates the destination before switching the catalog route. Failure leaves a resumable record and a single authoritative route. Reference the [shared contracts](../../../inception/contract-design/contract-summary.md) for route and store boundaries.

## Tenant administration and provider configuration

Apply BR2.1–BR2.3. Both portals and C02 enforce tenant, subject kind and operation permission server-side. Tenant admins can manage their tenant's users, client registrations, scopes, providers and consents as permitted. Use C05 for account and session actions, C06 for safe OIDC provider discovery and C07 for client policies. Changes use per-resource concurrency controls where required by the contracts. A provider change flows to the existing U2 sign-in runtime without a deploy. Read-only support sees permitted views through a separate authorization decision and cannot mutate records.

## Bootstrap and delegate administration

Apply BR3.1–BR3.2. Maintenance receives three immutable product-company member IDs. Verify distinct active accounts, verified identity and employee eligibility before applying the initial root grants as one operation. Log only permitted identifiers. Repeat bootstrap for the same members is idempotent. A different roster after initial setup uses the restricted maintenance procedure. The employee portal grants ordinary platform roles only, through super-admin authorization. Tenant role delegation checks the target tenant and existing role permissions.

## Exchange and use employee support access

Apply BR4.1–BR4.3. Validate the employee portal OAuth client and the current employee platform grant. Resolve the target tenant and its credentialless local support subject. Issue a short-lived access token with that subject and an opaque employee actor. Require the internal audience and support scope on every support request. Resource authorization distinguishes tenant admins from employee support subjects and checks the operation independently. Tenant records carry the local support ID, while the central history and official audit attribute the action to the employee. Record allowed and denied requests without raw tokens. Test with two tenants, an ordinary tenant admin, an ordinary OAuth client, a platform admin and a read-only support operator.

## Inputs

[Unit definition](../../../inception/units-generation/unit-of-work.md) · [Story map](../../../inception/units-generation/unit-of-work-story-map.md) · [User stories](../../../inception/user-stories/stories.md) · [Requirements](../../../inception/requirements-analysis/requirements.md) · [Component catalogue](../../../inception/domain-design/components.md) · [Bootstrap decision](functional-design-questions.md)
