# U4 entities

| Entity | Owning boundary | Identity and invariants |
|---|---|---|
| Tenant and route | Tenant Catalog (C04) | Tenant ID and unique slug, lifecycle status, storage tier, region and protected connection reference. Exactly one authoritative write route per tenant. |
| Provisioning operation | Tenant Catalog | Operation ID, requested slug, assigned tenant ID, state and retry evidence. The first human admin and credentialless support subject are tenant-scoped and retry-safe. |
| Storage move | Tenant Catalog | Tenant ID, operation ID, source and target references, phase and verification evidence. The source remains authoritative until verified cutover. |
| Employee role grant | Platform administration | Product-company tenant member ID, platform role, status and version. Platform root grants are maintenance-owned. |
| Tenant role grant | Tenant administration | Tenant ID, member ID, permissions and version. Role membership grants only permitted tenant operations. |
| Provider, client and scope policy | Client and account owners (C05–C07) | Tenant-scoped policy IDs, enabled state and version. Route credentials through approved secret references and protect outbound discovery and key retrieval. |
| Delegated support request | Employee support (C08) | Request ID, opaque employee ID, target tenant, outcome, timestamp and token issuance metadata. Store no raw token. |
| Administrative audit event | Audit (C10) | Stable event ID, scope, action, object and permitted opaque actor and target identifiers. |
