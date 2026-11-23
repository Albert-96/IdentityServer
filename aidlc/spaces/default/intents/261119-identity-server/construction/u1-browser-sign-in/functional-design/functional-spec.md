# Browser Sign-in Functional Specification

## Scope

U1 supplies the first runnable path through a single issuer, a configured tenant, an authorized confidential client, local credentials, and the sample API. It also supplies the shared Authorization data and audit submission contracts and the host's shared session foundations. Use the [approved sign-in and test registration mockups](../../../inception/refined-mockups/mockups.md) and the [approved UI control mapping](../../../inception/refined-mockups/design-system-mapping.md#frontend-implementation). The sample web app and API are verification fixtures.

## Workflows

### Register the confidential test client · US1.1

1. Start with a configured active tenant, a seeded local test user, and an authorized tenant administrator. The first slice exposes the minimal authorized registration form. The full management API and portal workflows are U4 scope.
2. Collect the client identity, display name, exact sign-in callback, optional post-logout URI list, authorization-code grant and allowed scopes. Authorize the caller and resolve all references in its tenant. Show invalid entries next to the corresponding field. If validation fails, leave the saved state intact.
3. Save the registration and protected secret verifier together. Expose any issued secret once through the authorized result and place the sample client's copy in its protected configuration. A concurrent duplicate returns a conflict. A lost result is reconciled by checking the existing registration before any further write.
4. Submit an audit event with the opaque tenant, actor and client IDs. Refuse to log raw form values, credentials or secrets. Rules BR1.1, BR1.2, BR5.1 and BR5.2 apply.

### Discover the tenant and sign in · US1.2, US2.1, US2.2 and US2.5

1. The sample web app starts an authorization-code request to the shared issuer with a client identifier, redirect URI, requested scopes, state and nonce as applicable, and an S256 PKCE challenge. The issuer creates an expiring authorization context and keeps the original request through discovery and credential submission.
2. Use a valid app-provided tenant hint first. Otherwise use a unique active email-domain match. When the input gives no unique match, ask for the organization code. Update the organization heading only once the tenant is resolved. Do not reveal account existence in discovery or denial.
3. Resolve the client under the selected tenant. Validate the exact callback, scope policy and PKCE challenge before using a client redirect. If a browser changes organization, resolve the client and policy again under the new tenant.
4. Verify local credentials and active membership in the resolved tenant. A tenant mismatch or invalid login returns neutral denial and clears the password. An unavailable identity or routing dependency prevents successful sign-in and shows a safe recovery state.
5. Establish the tenant-bound session and follow the configured consent policy. For the approved first-slice demo the seeded client may use its permitted first-party exemption. If consent is denied, issue no code. Automatic account creation and external federation belong to later units.
6. On approval, return a one-time authorization code to the exact registered callback and preserve the client state. The sample web app checks state, authenticates as the registered tenant client and presents the correct redirect and verifier. The issuer checks the code's stored request binding and consumes it atomically.
7. Issue authorized claims and tenant-bound access and ID tokens with the approved lifetime. A wrong verifier, tampered client, expired code, or repeated redemption issues no tokens. Rules BR2.1 through BR2.4 and BR4.1 apply.

### Call the sample API · US1.3

1. Obtain the issuer's public verification keys and independently configure the expected resource tenant, audience and scope.
2. Present the signed access token. Check its signature, issuer, type, audience and expiry before using claims for authorization. Confirm the expected tenant and scope before access.
3. A matching request succeeds. The same token presented under another trusted tenant context is denied without returning protected data. If required validation state is unavailable, reject the request. Rule BR3.1 applies.

### Verify shared foundations · US3.5, US5.5 and US6.2

1. Invoke the shared Authorization data contract with a verified privacy-request identity and exact tenant and subject. Resolve grants and token records under that binding, export only authorized metadata, or erase matching eligible records. Other tenants and ineligible records remain outside the operation.
2. Submit the sanitized authentication or client registration event with a stable ID. Verify expected attributes and absence of sensitive fields. A failed submission yields an explicit recovery signal. U5 handles collector and platform behavior.
3. Use the same keys and session state for replicas in one deployment. Read an existing unexpired session on a second instance using isolated fixtures. U6 runs the deployment-shaped failover and release checks. Rules BR3.2, BR4.2, BR5.1 and BR5.2 apply.

## States and transitions

| Object | Transitions and constraints |
|---|---|
| Browser form | Discovery → organization code required or credentials required → checking → redirected or denied. Store and validate continuation server-side. Use distinct loading, invalid input and service-unavailable feedback. |
| Registration | Editing → validating → saved, field errors, conflict or unavailable. Prevent duplicate submission while pending and keep valid non-secret inputs. Registration succeeds only after persistence. |
| Authorization request | Pending → code issued, denied or expired. Code issued → redeemed or expired. Redeemed, denied and expired are terminal. Repeated requests cannot recreate an active code. |
| Session | Active → revoked or expired. Expiry is enforced at the configured deadline on every replica. A later eligible sign-in creates a new session. |

## First-slice verification

| Criterion | Observable check within U1 |
|---|---|
| AC1.1.1 | A valid registration persists only in the configured tenant. Invalid callback and duplicate identifier are rejected without corrupting the existing registration. |
| AC1.2.1 | Browser sign-in returns through its registered callback. A correct PKCE verifier succeeds. A wrong verifier, repeated code and concurrent second redemption yield no tokens. |
| AC1.3.1 | A correctly signed token succeeds only for the expected tenant and scope. Verify denial with separately configured tenant context. |
| AC2.1.1 and AC2.1.2 | Exercise valid hint, unique domain, ambiguous domain and organization code, including equal identifiers across tenants. A user without membership cannot obtain a session or tokens. |
| AC2.2.1 and AC2.5.1 | Verify tenant-local credential matching and the discovery and sign-in UI's keyboard, labeling, error focus and status behavior. U2 owns the full password-policy and account messaging cases. |
| AC3.5.1 | Exercise export and erasure through the scoped Authorization contract with unrelated tenant records present. U2 handles the full request workflow, and U6 exercises the assembled behavior. |
| AC5.5.1 and AC5.5.3 | Exercise known and unknown sign-in and authorized registration. Verify event fields and the absence of raw identities or credentials. U5 verifies platform search, export, and recovery under AC5.5.2. U4 owns employee and platform scope cases under AC5.5.4. |
| AC6.2.1 | Verify an existing session across test replicas using the shared key and session configuration. Integrated failover and capacity checks are U6 scope. |

## Entity relationships

```mermaid
erDiagram
  TENANT_RECORD ||--o{ EMAIL_DOMAIN_MAPPING : owns
  TENANT_RECORD ||--o{ TENANT_USER : owns
  TENANT_RECORD ||--o{ APPLICATION : owns
  TENANT_RECORD ||--o{ API_RESOURCE : owns
  API_RESOURCE ||--o{ API_SCOPE : defines
  TENANT_USER ||--o{ ADMIN_ROLE_GRANT : holds
  TENANT_USER ||--o{ SESSION : opens
  TENANT_USER ||--o{ GRANT : authorizes
  APPLICATION ||--o{ GRANT : receives
  APPLICATION o|--o{ AUTHORIZATION_REQUEST : binds
  GRANT ||--o{ TOKEN : records
```

Text fallback. TenantRecord owns domain mappings, users, applications and API resources. Resources define scopes. A tenant user has sessions, role grants and authorization grants. An application contributes the client identity for a grant or an authorization request. A grant owns its user-bound token records. [Entity definitions](entities.md)

## Rules summary

| Rule | Behaviour |
|---|---|
| BR1.1 | Authorize test client registration |
| BR1.2 | Validate and commit a confidential registration |
| BR2.1 | Resolve the sign-in tenant in order |
| BR2.2 | Verify tenant-local credentials and membership |
| BR2.3 | Bind the authorization code to the browser request |
| BR2.4 | Redeem the code once and issue tenant-bound tokens |
| BR3.1 | Authorize the sample resource only for its expected tenant |
| BR3.2 | Share usable sessions across replicas |
| BR4.1 | Expose accessible sign-in and validation states |
| BR4.2 | Scope authorization export and erasure to the approved subject |
| BR5.1 | Limit Tier 2 event fields by event type |
| BR5.2 | Report audit submission outcomes under a stable event ID |

## Sources

- [Unit definitions](../../../inception/units-generation/unit-of-work.md)
- [Unit story map](../../../inception/units-generation/unit-of-work-story-map.md)
- [User stories and acceptance criteria](../../../inception/user-stories/stories.md)
- [Requirements](../../../inception/requirements-analysis/requirements.md)
- [Domain components](../../../inception/domain-design/components.md)
- [Contract summary](../../../inception/contract-design/contract-summary.md)
- [Business rules](rules.md)
