# U4 business rules

| ID | Rule |
|---|---|
| BR1.1 | Require authorized platform admin access through the internal portal to provision, suspend, reactivate or initiate moves. Reject the equivalent operations through C02. |
| BR1.2 | Reserve a unique tenant slug, seed the first admin and exactly one credentialless support subject, and publish an active pooled route only after verifying both. A retry resumes the same operation. |
| BR1.3 | Close tenant writes during a maintenance move, copy and validate tenant-scoped data and concurrency metadata, and switch the route only after destination verification. Keep the tenant closed if authority cannot be established after interruption. |
| BR2.1 | Require the requested operation and resource permissions on the resolved tenant. Require the tenant-admin API scope on C02 tenant-admin routes. |
| BR2.2 | Enforce C05–C07 policy validation for provider, client, scope and consent operations. Apply exact redirect matching, permitted grants and scopes, and trusted provider discovery. |
| BR2.3 | Read-only support can inspect permitted records within its authorized scope. Every mutating path independently requires mutation permission. |
| BR3.1 | Restricted maintenance binds the initial three root grants to three distinct existing verified product-company members. Fail without applying any grant if any binding is invalid. Subsequent root grants remain maintenance-only. |
| BR3.2 | Only a platform super admin manages employee platform admins. Authorized platform admins manage tenant admin membership from the employee portal. Tenant admins may delegate within their own tenant and permissions. |
| BR4.1 | Only the authenticated employee portal client and an authorized platform admin may obtain a delegated support access token. Resolve the support subject server-side. Bind the actor, tenant, support scope and internal audience. Set 10-minute expiry and issue no refresh token. |
| BR4.2 | Validate employee support tokens on a distinct authorization path. Require the actor, scope, tenant, audience and action permission. Write the local support subject to tenant CreatedBy fields. |
| BR4.3 | Record requests centrally and emit sanitized C10 outcomes. Platform-wide events omit target tenant. Tenant support events identify the employee actor and target tenant. U5 owns delivery and protection for accepted audit records. |
