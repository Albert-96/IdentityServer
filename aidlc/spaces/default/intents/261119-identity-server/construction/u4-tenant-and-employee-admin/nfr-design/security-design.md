# Security design

- **NFR1.1** Enforce tenant, operation and subject checks server-side on every portal and API route. Require HTTPS/HSTS, secure SameSite cookies and antiforgery checks on browser mutations. Tenant admin APIs also require the tenant-admin scope.
- **NFR1.2** Use a restricted maintenance command with three explicit immutable member IDs. Validate the product tenant and all three active verified employee accounts before one atomic write. Same-roster replays return the existing result. A conflicting roster fails and uses the restricted root-maintenance path.
- **NFR1.3** Authenticate the employee portal client, validate the employee subject credential and recheck the platform grant. A separate exchange policy resolves the tenant-local credentialless user, binds actor, audience, tenant and scope, and issues an access token for at most ten minutes. General exchange cannot select this policy, and resource authorization checks the bound values and operation.
- **NFR1.4** Validate provider metadata through the existing outbound trust policy. Store credentials in approved secret storage. Require independent penetration-testing evidence before go-live.
- **NFR6.1** Retain only approved opaque actor, target and outcome metadata in central history. Tenant operations use the local support subject as CreatedBy. Encrypt and place dedicated data according to the selected residency policy.

[Security requirements](../nfr-requirements/security-requirements.md) · [Shared contracts](../../../inception/contract-design/contract-summary.md)
