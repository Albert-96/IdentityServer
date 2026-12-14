# U4 NFR requirements questions

## Q1. Tenant storage move maintenance window

Tenant storage moves pause writes while the destination is validated and the authoritative route changes. Should U4 target a maximum 30-minute write pause per tenant and defer moves that cannot fit, or require an approved window for each tenant based on a preflight estimate? Provisioning new pooled tenants remains online.

[Answer]: Require a preflight estimate and approve a maintenance window for each tenant. There is no fixed maximum duration at this stage.
