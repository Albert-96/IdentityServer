# Identity Server Contract Summary

One ASP.NET Core application hosts the issuer and product surfaces. The account, OAuth, and administration units extend that executable through in-process contracts. The schema migration executable is separate. HTTPS contracts expose the issuer, tenant management API, and restricted health probes. External identity and messaging providers and the observability platform are connected through adapters.

## Contracts

| # | Provider unit or system | Consumer | Mechanism | Owner |
|---|---|---|---|---|
| C01 | U1, extended by U3 | External web, SPA, mobile, service, device clients and resource APIs | OAuth 2.0 and OpenID Connect over HTTPS | Authorization |
| C02 | U4 | External tenant integrations | Versioned JSON REST API | Administration |
| C03 | U1, extended by U3 | U4 and external resource API hosts | Validation package or middleware | ApiValidation |
| C04 | U1 | U2, U3, U4, U5 | Tenant, client, and session interfaces | Tenant, ClientRegistry, Identity, Authorization |
| C05 | U2 | U4 and in-host account UI | Account, consent, and provider operations | Identity and Authorization |
| C06 | External identity, email, and SMS providers | U2 | Provider protocols and adapter interface | Identity owns adapters |
| C07 | U3 | U4 | Client, scope, resource, and token policy interfaces | ClientRegistry and Authorization |
| C08 | U3 protocol engine and U4 employee support policy | U4 internal employee portal and tenant operation handlers | Token exchange and in-process authorization | Authorization and Administration |
| C09 | U1 | U2, U3, U6 verification | Scoped Authorization data interface | Authorization |
| C10 | U1 and U5 | U1, U2, U3, U4, U5 event producers | In-process audit submission and shared event schema | Audit |
| C11 | U5 | External observability platform and authorized operators | OTLP and platform access policies | ServiceOperations and Audit |
| C12 | U1–U4 schema owners, with U5 migration runner | U5 schema migration and pruning, U6 verification | Shared migration artifact and execution contract | Tenant and schema owners, with ServiceOperations |
| C13 | U1 and shared key/session infrastructure | Identity Server replicas, U6 verification | Shared Data Protection key and Redis session configuration | Identity host and ServiceOperations |
| C14 | U1–U5 | U6 | Build and verification artifacts | Respective artifact producers |
| C15 | U5 | Internal infrastructure monitors | Restricted HTTP probes | ServiceOperations |

## C01 · OAuth and OpenID Connect endpoints

U1 delivers the browser sign-in contract used by the sample app and API. U3 adds the public-client, service, and device profiles and optional protocol extensions. Consumers discover URLs from one shared issuer. Tokens carry the authorized tenant claim. Audience, role and scope control API access. The authorization flow binds the registered client, exact redirect URI, resolved tenant, and S256 PKCE to the authorization code. The logout flow independently matches the exact registered post-logout URI, closes the central session, and revokes its linked refresh tokens.

- For browser authorization, tenant discovery follows the approved app hint, domain, and organization-code rules. For a non-browser request with an ambiguous client ID, a tenant hint selects a candidate registration before the client is authenticated against that tenant. Codes, refresh tokens, bound device requests, and exchanges retain their validated tenant context. A hint cannot switch a bound grant to another tenant.
- Confidential clients use a configured authentication method, including hashed shared secrets or private-key JWT assertions where registered. PAR, general token exchange, DPoP, and mTLS are enabled per permitted client and endpoint. Sender-constrained APIs enforce the configured proof or certificate binding. General exchange is distinct from employee support exchange in C08.
- Access token validation uses signed JWTs by default. Optional encrypted or opaque formats follow resource policy. Introspection reports active status only to an authorized resource server. JWT validation can continue until expiry with published keys. Refresh, token lifetimes, reuse handling, and consent rules follow FR21, FR23, and FR24. Maintain signing-key overlap through the last affected token's expiry.
- Clients follow the grant-specific status, error, and polling semantics. An ambiguous outcome on a code, refresh, exchange, or credential operation uses the applicable protocol recovery path. The management API's retry and error envelope apply to C02.

```yaml
openapi: "3.1.0"
info: {"title":"Identity Server OAuth and OpenID Connect","version":"1.0.0"}
servers:
  -
    url: "https://identity.example.test"
    description: "Illustrative HTTPS issuer. Clients use discovery for deployment URLs."
paths:
  "/.well-known/openid-configuration":
    get:
      summary: "Discover the shared issuer and enabled endpoints"
      responses:
        "200":
          description: "Discovery metadata and capability flags."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Discovery"}
  "/.well-known/jwks":
    get:
      summary: "Read the current and retained public signing keys"
      responses:
        "200":
          description: "Public key set. Private key material is excluded."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Jwks"}
  "/connect/authorize":
    get:
      summary: "Begin Authorization Code with S256 PKCE"
      description: "Direct requests require client_id, response_type, redirect_uri, scope, code_challenge and code_challenge_method. A PAR request uses a bound request_uri with client_id. Preserve state across the validated redirect. Reject unsafe or unregistered destinations on the issuer."
      parameters:
        -
          name: client_id
          in: query
          required: false
          schema: {"type":"string","minLength":1}
        -
          name: request_uri
          in: query
          required: false
          schema: {"type":"string"}
        -
          name: response_type
          in: query
          required: false
          schema: {"const":"code"}
        -
          name: redirect_uri
          in: query
          required: false
          schema: {"type":"string","format":"uri"}
        -
          name: scope
          in: query
          required: false
          schema: {"type":"string"}
        -
          name: code_challenge
          in: query
          required: false
          schema: {"type":"string"}
        -
          name: code_challenge_method
          in: query
          required: false
          schema: {"const":"S256"}
        -
          name: state
          in: query
          required: false
          schema: {"type":"string"}
        -
          name: nonce
          in: query
          required: false
          schema: {"type":"string"}
        -
          name: acr_values
          in: query
          required: false
          schema: {"type":"string"}
        -
          name: tenant_hint
          in: query
          required: false
          schema: {"type":"string"}
        -
          name: max_age
          in: query
          required: false
          schema: {"type":"integer","minimum":0}
      responses:
        "200":
          description: "Issuer-hosted sign-in or consent UI."
          content:
            "text/html":
              schema: {"type":"string"}
        "302":
          description: "Validated client callback or issuer continuation."
          headers:
            Location:
              description: "Protocol redirect or approved browser continuation."
              schema: {"type":"string","format":"uri"}
        "400":
          description: "Issuer error when redirect is unavailable or untrusted."
          content:
            "text/html":
              schema: {"type":"string"}
  "/connect/token":
    post:
      summary: "Exchange a code, refresh token, client credentials, device code, or subject token"
      description: "Use the configured client authentication method. An authorization code requires code, redirect_uri and code_verifier and is bound to the authorization request. Refresh requires refresh_token, device grant requires device_code, and exchange requires subject_token and subject_token_type. A client-credentials request with an ambiguous client_id uses tenant_hint to select a candidate registration before client authentication. The hint alone grants no authority."
      requestBody:
        required: true
        content:
          "application/x-www-form-urlencoded":
            schema:
              type: object
              required: ["grant_type"]
              properties:
                grant_type:
                  type: string
                  enum:
                    - authorization_code
                    - refresh_token
                    - client_credentials
                    - "urn:ietf:params:oauth:grant-type:device_code"
                    - "urn:ietf:params:oauth:grant-type:token-exchange"
                client_id: {"type":"string","minLength":1}
                client_secret: {"type":"string"}
                client_assertion_type: {"type":"string"}
                client_assertion: {"type":"string"}
                code: {"type":"string"}
                code_verifier: {"type":"string"}
                redirect_uri: {"type":"string","format":"uri"}
                refresh_token: {"type":"string"}
                device_code: {"type":"string"}
                scope: {"type":"string"}
                tenant_hint: {"type":"string"}
                subject_token: {"type":"string"}
                subject_token_type: {"type":"string"}
                requested_token_type: {"type":"string"}
                audience: {"type":"string"}
                resource:
                  type: array
                  items: {"type":"string","format":"uri"}
                target_tenant_id: {"type":"string","minLength":1}
      responses:
        "200":
          description: "Grant-specific token response with no-store."
          headers:
            Cache-Control:
              description: no-store
              schema: {"const":"no-store"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/TokenResponse"}
        "400":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
        "401":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
        "429":
          description: "Rate limit."
          headers:
            Retry-After:
              description: "Server retry guidance when available."
              schema: {"type":"string"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
  "/connect/userinfo":
    get:
      summary: "Read authorized user claims"
      security:
        -
          AccessToken: []
        -
          DpopToken: []
      responses:
        "200":
          description: "Claims allowed by the grant, including sub."
          content:
            "application/json":
              schema:
                type: object
                required: ["sub"]
                properties:
                  sub: {"type":"string","minLength":1}
        "401":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
        "403":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
  "/connect/introspect":
    post:
      summary: "Check token status for an authorized resource server"
      description: "Authenticate the resource server and scope disclosure to its audience and tenant. An inactive or undisclosable token yields active false."
      requestBody:
        required: true
        content:
          "application/x-www-form-urlencoded":
            schema:
              type: object
              required: ["token"]
              properties:
                token: {"type":"string"}
                token_type_hint: {"type":"string"}
      responses:
        "200":
          description: "Token status and permitted metadata."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Introspection"}
        "400":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
        "401":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
  "/connect/revoke":
    post:
      summary: "Revoke an owned token where supported"
      description: "Authenticate or bind the caller according to the registered client. Revocation status disclosure follows the protocol."
      requestBody:
        required: true
        content:
          "application/x-www-form-urlencoded":
            schema:
              type: object
              required: ["token"]
              properties:
                token: {"type":"string"}
                token_type_hint: {"type":"string"}
      responses:
        "200": {"description":"Accepted according to the OAuth revocation profile."}
        "400":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
        "401":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
  "/connect/par":
    post:
      summary: "Push an authorization request for an enabled client"
      requestBody:
        required: true
        content:
          "application/x-www-form-urlencoded":
            schema:
              type: object
              required:
                - client_id
                - response_type
                - redirect_uri
                - scope
                - code_challenge
                - code_challenge_method
                - state
                - nonce
                - acr_values
                - tenant_hint
                - max_age
              properties:
                client_id: {"type":"string","minLength":1}
                response_type: {"const":"code"}
                redirect_uri: {"type":"string","format":"uri"}
                scope: {"type":"string"}
                code_challenge: {"type":"string"}
                code_challenge_method: {"const":"S256"}
                state: {"type":"string"}
                nonce: {"type":"string"}
                acr_values: {"type":"string"}
                tenant_hint: {"type":"string"}
                max_age: {"type":"integer","minimum":0}
      responses:
        "201":
          description: "Bound request handle and lifetime."
          content:
            "application/json":
              schema:
                type: object
                required: ["request_uri","expires_in"]
                properties:
                  request_uri: {"type":"string"}
                  expires_in: {"type":"integer"}
        "400":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
        "401":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
  "/connect/device":
    post:
      summary: "Start an enabled Device Authorization flow"
      description: "The browser verification route returned in verification_uri requires user sign-in and consent as applicable."
      requestBody:
        required: true
        content:
          "application/x-www-form-urlencoded":
            schema:
              type: object
              required: ["client_id"]
              properties:
                client_id: {"type":"string","minLength":1}
                scope: {"type":"string"}
                tenant_hint: {"type":"string"}
      responses:
        "200":
          description: "Device polling code and browser verification details."
          content:
            "application/json":
              schema:
                type: object
                required: ["device_code","user_code","verification_uri","expires_in"]
                properties:
                  device_code: {"type":"string"}
                  user_code: {"type":"string"}
                  verification_uri: {"type":"string","format":"uri"}
                  verification_uri_complete: {"type":"string","format":"uri"}
                  expires_in: {"type":"integer"}
                  interval: {"type":"integer"}
        "400":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
        "401":
          description: "Protocol error. No management problem envelope."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/OAuthError"}
  "/connect/logout":
    get:
      summary: "End the central session and revoke linked refresh tokens"
      description: "Validate the RP and registered post-logout redirect target independently of sign-in redirects. Use an issuer-owned result when a validated external redirect is unavailable."
      parameters:
        -
          name: id_token_hint
          in: query
          required: false
          schema: {"type":"string"}
        -
          name: client_id
          in: query
          required: false
          schema: {"type":"string"}
        -
          name: post_logout_redirect_uri
          in: query
          required: false
          schema: {"type":"string","format":"uri"}
        -
          name: state
          in: query
          required: false
          schema: {"type":"string"}
      responses:
        "200":
          description: "Issuer logout confirmation or completion UI."
          content:
            "text/html":
              schema: {"type":"string"}
        "302":
          description: "Exact registered post-logout destination."
          headers:
            Location:
              description: "Protocol redirect or approved browser continuation."
              schema: {"type":"string","format":"uri"}
        "400":
          description: "Invalid request without external redirection."
          content:
            "text/html":
              schema: {"type":"string"}
    post:
      summary: "End the central session and revoke linked refresh tokens"
      description: "Validate the RP and registered post-logout redirect target independently of sign-in redirects. Use an issuer-owned result when a validated external redirect is unavailable."
      requestBody:
        required: false
        content:
          "application/x-www-form-urlencoded":
            schema:
              type: object
              properties:
                id_token_hint: {"type":"string"}
                client_id: {"type":"string","minLength":1}
                post_logout_redirect_uri: {"type":"string","format":"uri"}
                state: {"type":"string"}
      responses:
        "200":
          description: "Issuer logout confirmation or completion UI."
          content:
            "text/html":
              schema: {"type":"string"}
        "302":
          description: "Exact registered post-logout destination."
          headers:
            Location:
              description: "Protocol redirect or approved browser continuation."
              schema: {"type":"string","format":"uri"}
        "400":
          description: "Invalid request without external redirection."
          content:
            "text/html":
              schema: {"type":"string"}
  "/connect/verify":
    get:
      summary: "Open the device user-code verification UI"
      parameters:
        -
          name: user_code
          in: query
          schema: {"type":"string"}
      responses:
        "200":
          description: "Device verification or sign-in UI."
          content:
            "text/html":
              schema: {"type":"string"}
components:
  securitySchemes:
    AccessToken: {"type":"http","scheme":"bearer"}
    DpopToken:
      type: http
      scheme: DPoP
      description: "Send the DPoP proof header with a configured DPoP-bound access token."
  schemas:
    Discovery:
      type: object
      required:
        - issuer
        - authorization_endpoint
        - token_endpoint
        - jwks_uri
        - response_types_supported
        - subject_types_supported
        - id_token_signing_alg_values_supported
      properties:
        issuer: {"type":"string","format":"uri"}
        authorization_endpoint: {"type":"string","format":"uri"}
        token_endpoint: {"type":"string","format":"uri"}
        jwks_uri: {"type":"string","format":"uri"}
        userinfo_endpoint: {"type":"string","format":"uri"}
        introspection_endpoint: {"type":"string","format":"uri"}
        revocation_endpoint: {"type":"string","format":"uri"}
        end_session_endpoint: {"type":"string","format":"uri"}
        device_authorization_endpoint: {"type":"string","format":"uri"}
        pushed_authorization_request_endpoint: {"type":"string","format":"uri"}
        response_types_supported:
          type: array
          items: {"type":"string","minLength":1}
        subject_types_supported:
          type: array
          items: {"type":"string","minLength":1}
        id_token_signing_alg_values_supported:
          type: array
          items: {"type":"string","minLength":1}
        grant_types_supported:
          type: array
          items: {"type":"string","minLength":1}
        token_endpoint_auth_methods_supported:
          type: array
          items: {"type":"string","minLength":1}
        code_challenge_methods_supported:
          type: array
          items: {"const":"S256"}
    Jwks:
      type: object
      required: ["keys"]
      properties:
        keys:
          type: array
          items:
            type: object
            required: ["kty"]
            properties:
              kty: {"type":"string","minLength":1}
              kid: {"type":"string","minLength":1}
              alg: {"type":"string","minLength":1}
              use: {"type":"string","minLength":1}
              n: {"type":"string"}
              e: {"type":"string"}
              crv: {"type":"string"}
              x: {"type":"string"}
              y: {"type":"string"}
    TokenResponse:
      type: object
      required: ["access_token","token_type"]
      properties:
        access_token: {"type":"string"}
        token_type: {"type":"string"}
        expires_in: {"type":"integer"}
        scope: {"type":"string"}
        id_token: {"type":"string"}
        refresh_token: {"type":"string"}
        issued_token_type: {"type":"string"}
    Introspection:
      type: object
      required: ["active"]
      properties:
        active: {"type":"boolean"}
        sub: {"type":"string","minLength":1}
        tenant_id: {"type":"string","minLength":1}
        scope: {"type":"string"}
        client_id: {"type":"string","minLength":1}
        exp: {"type":"integer"}
        aud:
          oneOf:
            - {"type":"string","minLength":1}
            -
              type: array
              items: {"type":"string","minLength":1}
        cnf: {"type":"object"}
    OAuthError:
      type: object
      required: ["error"]
      properties:
        error: {"type":"string","minLength":1}
        error_description: {"type":"string"}
        error_uri: {"type":"string","format":"uri"}
```

Protocol definitions remain authoritative for grant-specific fields, security proofs, and wire behavior. [OpenID Connect Core](https://openid.net/specs/openid-connect-core-1_0.html) · [Discovery](https://openid.net/specs/openid-connect-discovery-1_0.html) · [RP-Initiated Logout](https://openid.net/specs/openid-connect-rpinitiated-1_0.html) · [OAuth Security BCP](https://www.rfc-editor.org/rfc/rfc9700.html) · [Device Authorization](https://www.rfc-editor.org/rfc/rfc8628.html) · [PAR](https://www.rfc-editor.org/rfc/rfc9126.html) · [Token Exchange](https://www.rfc-editor.org/rfc/rfc8693.html) · [Introspection](https://www.rfc-editor.org/rfc/rfc7662.html) · [Revocation](https://www.rfc-editor.org/rfc/rfc7009.html) · [DPoP](https://www.rfc-editor.org/rfc/rfc9449.html) · [Mutual TLS](https://www.rfc-editor.org/rfc/rfc8705.html)

## C02 · Tenant management API

- Use `/api/v1` and tenant-relative resource paths. Establish tenant context from the validated management access token's `tenant_id`. Authorization also checks the management audience, `tenant-admin` scope, role and operation permission. Qualify resource and cursor lookups with the authenticated tenant. A reference that does not resolve within the tenant returns the same response as an unknown resource. The management surface covers the caller's tenant records. Global lifecycle, employee role management, and delegated employee operations use the employee portal.
- Use `application/problem+json` with a stable `code` and a correlation ID. Validation errors include a field path and stable code, for example `postLogoutRedirectUris[0]` with `invalid_uri`. Keep sign-in and post-logout URI lists separate, validate each entry under registration policy, and leave stored configuration intact on validation failure. Use a vetted tenant-bound reference for provider credentials. Tenant user email changes follow the confirmed account workflow.
- Return a strong opaque `ETag` for a resource representation. Require one current `If-Match` tag on versioned mutations and evaluate it atomically with the write. Use `428` for a missing precondition and `412` for a stale version. A caller reloads the resource before deciding whether to resubmit.
- Endpoints that declare `Idempotency-Key` deduplicate by tenant, authenticated actor, client, operation, and key. Authorize every request, including a replay. Bind the key to the canonical validated request and any precondition. Same key and request returns the original completed response before re-evaluating its now-stale precondition. Reuse with different input yields `409` and `idempotency_key_conflict`. A matching in-flight request yields `409` and `idempotency_in_progress`; the response can include `Retry-After`. Publish a replay window before launch. Commit the mutation and replay outcome together and queue side effects durably once. Persist replay responses without raw secrets and keep response data subject to the applicable retention and erasure rules.
- In-house HTTP clients use one Polly-backed resilience policy per outbound call. Apply a small retry cap, a total deadline, backoff with jitter, and a circuit breaker. Honor applicable `Retry-After` guidance within the deadline. Retry transient failures only for reads and explicitly replay-safe writes with the same request and key. For a conditional edit or deletion with an ambiguous outcome, reload before resubmitting. Validation, permission, and stale-version responses require caller action. One-time credential issuance requires reconciliation after an ambiguous response.
- A provider issuer or a client JWKS URL is accepted only under the outbound destination policy in C06. Return a field-specific `outbound_destination_denied` error for an unapproved destination. Apply the same policy again whenever a configured address or discovered endpoint is fetched.
- Within v1, add optional fields and compatible operations. Keep required inputs and existing meanings stable. Publish a separate major route for breaking changes with a migration and deprecation plan.

### One-time secret issuance and recovery

The caller supplies a new `Credential-Operation-Id` and the current client `If-Match` version for rotation or recovery. The server commits the credential hash, rotation metadata, and operation identity together, scoped to the validated tenant and registered client. Repeating a completed operation ID returns `409 credential_operation_already_recorded` and leaves the credential state intact. The operation ID lets the caller reconcile a write whose response was lost. The plaintext secret is returned only on a successful issuance response and is excluded from the database, audit, and replay state.

After a lost response, an authorized caller reads the client details with its operation ID to check whether that exact operation committed. The result shows the active credential IDs, any overlap deadline, and the queried operation's status. If the lost operation committed and its newly issued secret is still current, call the recovery operation with that operation ID, a new `Credential-Operation-Id`, and the current resource version. Recovery atomically replaces and revokes the unreceived secret. It preserves any still-valid predecessor through its original overlap deadline. It neither extends that deadline nor reactivates expired or revoked credentials. A superseded operation returns a state conflict. If a queried operation has no recorded commit, reconcile the current resource state before issuing a new write.

Validate a usable shared secret by authenticating at `/connect/token` with a grant enabled for that registration. Health probes report infrastructure status. Issued tokens follow their own validity and revocation rules. [OAuth client authentication](https://www.rfc-editor.org/rfc/rfc6749.html#section-3.2.1)

```yaml
openapi: "3.1.0"
info:
  title: "Identity Server tenant management"
  version: "1.0.0"
  description: "Tenant context comes exclusively from the validated management API access token. Each operation requires tenant-admin scope and applicable resource and operation authorization."
servers:
  - {"url":"/api/v1"}
security:
  -
    TenantAccessToken: []
paths:
  "/users":
    get:
      tags: ["Users"]
      operationId: listUsers
      summary: "List tenant user records in the current tenant"
      parameters:
        - {"$ref":"#/components/parameters/Cursor"}
        - {"$ref":"#/components/parameters/Limit"}
      responses:
        "200":
          description: "Page of tenant-scoped results."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/UserPage"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    post:
      tags: ["Users"]
      operationId: createUser
      summary: "Create a tenant user"
      parameters:
        - {"$ref":"#/components/parameters/IdempotencyKey"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/UserInput"}
      responses:
        "201":
          description: "Created resource or the original result for the same authorized request."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
            Location: {"$ref":"#/components/headers/ResourceLocation"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/User"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/users/{userId}":
    parameters:
      -
        name: userId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    get:
      tags: ["Users"]
      operationId: getUser
      summary: "Read one tenant user"
      responses:
        "200":
          description: "Current resource version."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/User"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    put:
      tags: ["Users"]
      operationId: replaceUser
      summary: "Replace the editable fields of a tenant user"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/UserUpdate"}
      responses:
        "200":
          description: "Updated resource and new version."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/User"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    delete:
      tags: ["Users"]
      operationId: deleteUser
      summary: "Delete a tenant user"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
      responses:
        "204": {"description":"Completed."}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/clients":
    get:
      tags: ["Clients"]
      operationId: listClients
      summary: "List client registration records in the current tenant"
      parameters:
        - {"$ref":"#/components/parameters/Cursor"}
        - {"$ref":"#/components/parameters/Limit"}
      responses:
        "200":
          description: "Page of tenant-scoped results."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ClientPage"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    post:
      tags: ["Clients"]
      operationId: createClient
      summary: "Create a client registration"
      parameters:
        - {"$ref":"#/components/parameters/IdempotencyKey"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/ClientInput"}
      responses:
        "201":
          description: "Created resource or the original result for the same authorized request."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
            Location: {"$ref":"#/components/headers/ResourceLocation"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Client"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/clients/{clientId}":
    parameters:
      -
        name: clientId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    get:
      tags: ["Clients"]
      operationId: getClient
      summary: "Read one client registration"
      description: "Credential metadata is visible to authorized credential operators. Use credentialOperationId to reconcile a specific issuance or recovery."
      parameters:
        - {"$ref":"#/components/parameters/CredentialOperationQuery"}
      responses:
        "200":
          description: "Current resource version and credential metadata when authorized."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Client"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    put:
      tags: ["Clients"]
      operationId: replaceClient
      summary: "Replace the editable fields of a client registration"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/ClientUpdate"}
      responses:
        "200":
          description: "Updated resource and new version."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Client"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    delete:
      tags: ["Clients"]
      operationId: deleteClient
      summary: "Delete a client registration"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
      responses:
        "204": {"description":"Completed."}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/scopes":
    get:
      tags: ["Scopes"]
      operationId: listScopes
      summary: "List API scope records in the current tenant"
      parameters:
        - {"$ref":"#/components/parameters/Cursor"}
        - {"$ref":"#/components/parameters/Limit"}
      responses:
        "200":
          description: "Page of tenant-scoped results."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ScopePage"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    post:
      tags: ["Scopes"]
      operationId: createScope
      summary: "Create a API scope"
      parameters:
        - {"$ref":"#/components/parameters/IdempotencyKey"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/ScopeInput"}
      responses:
        "201":
          description: "Created resource or the original result for the same authorized request."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
            Location: {"$ref":"#/components/headers/ResourceLocation"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Scope"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/scopes/{scopeId}":
    parameters:
      -
        name: scopeId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    get:
      tags: ["Scopes"]
      operationId: getScope
      summary: "Read one API scope"
      responses:
        "200":
          description: "Current resource version."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Scope"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    put:
      tags: ["Scopes"]
      operationId: replaceScope
      summary: "Replace the editable fields of a API scope"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/ScopeInput"}
      responses:
        "200":
          description: "Updated resource and new version."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Scope"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    delete:
      tags: ["Scopes"]
      operationId: deleteScope
      summary: "Delete a API scope"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
      responses:
        "204": {"description":"Completed."}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/resources":
    get:
      tags: ["Resources"]
      operationId: listResources
      summary: "List API resource records in the current tenant"
      parameters:
        - {"$ref":"#/components/parameters/Cursor"}
        - {"$ref":"#/components/parameters/Limit"}
      responses:
        "200":
          description: "Page of tenant-scoped results."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ApiResourcePage"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    post:
      tags: ["Resources"]
      operationId: createApiResource
      summary: "Create a API resource"
      parameters:
        - {"$ref":"#/components/parameters/IdempotencyKey"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/ResourceInput"}
      responses:
        "201":
          description: "Created resource or the original result for the same authorized request."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
            Location: {"$ref":"#/components/headers/ResourceLocation"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ApiResource"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/resources/{resourceId}":
    parameters:
      -
        name: resourceId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    get:
      tags: ["Resources"]
      operationId: getApiResource
      summary: "Read one API resource"
      responses:
        "200":
          description: "Current resource version."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ApiResource"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    put:
      tags: ["Resources"]
      operationId: replaceApiResource
      summary: "Replace the editable fields of a API resource"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/ResourceInput"}
      responses:
        "200":
          description: "Updated resource and new version."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ApiResource"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    delete:
      tags: ["Resources"]
      operationId: deleteApiResource
      summary: "Delete a API resource"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
      responses:
        "204": {"description":"Completed."}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/identity-providers":
    get:
      tags: ["IdentityProviders"]
      operationId: listIdentityProviders
      summary: "List external identity provider records in the current tenant"
      parameters:
        - {"$ref":"#/components/parameters/Cursor"}
        - {"$ref":"#/components/parameters/Limit"}
      responses:
        "200":
          description: "Page of tenant-scoped results."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ProviderPage"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    post:
      tags: ["IdentityProviders"]
      operationId: createProvider
      summary: "Create a external identity provider"
      parameters:
        - {"$ref":"#/components/parameters/IdempotencyKey"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/ProviderInput"}
      responses:
        "201":
          description: "Created resource or the original result for the same authorized request."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
            Location: {"$ref":"#/components/headers/ResourceLocation"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Provider"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/identity-providers/{providerId}":
    parameters:
      -
        name: providerId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    get:
      tags: ["IdentityProviders"]
      operationId: getProvider
      summary: "Read one external identity provider"
      responses:
        "200":
          description: "Current resource version."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Provider"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    put:
      tags: ["IdentityProviders"]
      operationId: replaceProvider
      summary: "Replace the editable fields of a external identity provider"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/ProviderInput"}
      responses:
        "200":
          description: "Updated resource and new version."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Provider"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    delete:
      tags: ["IdentityProviders"]
      operationId: deleteProvider
      summary: "Delete a external identity provider"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
      responses:
        "204": {"description":"Completed."}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/consents":
    get:
      tags: ["Consents"]
      operationId: listConsents
      summary: "List consent grant records in the current tenant"
      parameters:
        - {"$ref":"#/components/parameters/Cursor"}
        - {"$ref":"#/components/parameters/Limit"}
      responses:
        "200":
          description: "Page of tenant-scoped results."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ConsentPage"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/consents/{consentId}":
    parameters:
      -
        name: consentId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    get:
      tags: ["Consents"]
      operationId: getConsent
      summary: "Read one consent grant"
      responses:
        "200":
          description: "Current resource version."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Consent"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
    delete:
      tags: ["Consents"]
      operationId: deleteConsent
      summary: "Revoke the consent grant and disable refresh under it"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
      responses:
        "204": {"description":"Completed."}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/invitations":
    post:
      tags: ["Users"]
      operationId: createInvitation
      summary: "Record an invitation and queue delivery"
      parameters:
        - {"$ref":"#/components/parameters/IdempotencyKey"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/InvitationInput"}
      responses:
        "201":
          description: "Invitation created. Its status tracks delivery."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
            Location: {"$ref":"#/components/headers/ResourceLocation"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Invitation"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/invitations/{invitationId}":
    parameters:
      -
        name: invitationId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    get:
      tags: ["Users"]
      operationId: getInvitation
      summary: "Read invitation status"
      responses:
        "200":
          description: "Current invitation."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/Invitation"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/users/{userId}/disable":
    parameters:
      -
        name: userId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    post:
      tags: ["Users"]
      operationId: disableUser
      summary: "Disable the user"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
        - {"$ref":"#/components/parameters/IdempotencyKey"}
      responses:
        "200":
          description: "Updated user or original completed result."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/User"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/users/{userId}/unlock":
    parameters:
      -
        name: userId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    post:
      tags: ["Users"]
      operationId: unlockUser
      summary: "Unlock the user"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
        - {"$ref":"#/components/parameters/IdempotencyKey"}
      responses:
        "200":
          description: "Updated user or original completed result."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/User"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/users/{userId}/require-password-reset":
    parameters:
      -
        name: userId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    post:
      tags: ["Users"]
      operationId: requirePasswordResetUser
      summary: "Require password reset"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
        - {"$ref":"#/components/parameters/IdempotencyKey"}
      responses:
        "200":
          description: "Updated user or original completed result."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/User"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/users/{userId}/enable":
    parameters:
      -
        name: userId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    post:
      tags: ["Users"]
      operationId: enableUser
      summary: "Enable a disabled user"
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
        - {"$ref":"#/components/parameters/IdempotencyKey"}
      responses:
        "200":
          description: "Updated user or original completed result."
          headers:
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/User"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/clients/{clientId}/rotate-secret":
    parameters:
      -
        name: clientId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    post:
      tags: ["Clients"]
      operationId: rotateClientSecret
      summary: "Issue or rotate a secret for an eligible confidential client"
      description: "Requires credential management permission. Record the caller's operation ID with the committed credential. Reconcile an ambiguous response using getClient."
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
        - {"$ref":"#/components/parameters/CredentialOperationHeader"}
      responses:
        "200":
          description: "One-time secret and previous credential overlap deadline."
          headers:
            Cache-Control:
              description: no-store
              schema: {"const":"no-store"}
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/SecretIssue"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
  "/clients/{clientId}/recover-secret":
    parameters:
      -
        name: clientId
        in: path
        required: true
        schema: {"type":"string","minLength":1,"maxLength":200}
    post:
      tags: ["Clients"]
      operationId: recoverClientSecret
      summary: "Replace the current credential after a lost issuance response"
      description: "Requires credential management permission and a committed lost-operation ID pointing to the current secret. Revoke that secret and preserve its predecessor's existing overlap deadline."
      parameters:
        - {"$ref":"#/components/parameters/IfMatch"}
        - {"$ref":"#/components/parameters/CredentialOperationHeader"}
      requestBody:
        required: true
        content:
          "application/json":
            schema: {"$ref":"#/components/schemas/SecretRecoveryInput"}
      responses:
        "200":
          description: "Replacement one-time secret and existing overlap deadline, if applicable."
          headers:
            Cache-Control:
              description: no-store
              schema: {"const":"no-store"}
            ETag: {"$ref":"#/components/headers/VersionTag"}
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/SecretIssue"}
        "400": {"$ref":"#/components/responses/Problem400"}
        "401": {"$ref":"#/components/responses/Problem401"}
        "403": {"$ref":"#/components/responses/Problem403"}
        "404": {"$ref":"#/components/responses/Problem404"}
        "409": {"$ref":"#/components/responses/Problem409"}
        "412": {"$ref":"#/components/responses/Problem412"}
        "428": {"$ref":"#/components/responses/Problem428"}
        "429": {"$ref":"#/components/responses/Problem429"}
        "503": {"$ref":"#/components/responses/Problem503"}
components:
  securitySchemes:
    TenantAccessToken:
      type: http
      scheme: bearer
      description: "OAuth access token issued for the management API with tenant-admin scope."
  headers:
    VersionTag:
      description: "Strong opaque version tag for this resource."
      schema: {"type":"string"}
    ResourceLocation:
      description: "Path of the tenant-relative resource."
      schema: {"type":"string"}
    RetryAfter:
      description: "Minimum wait before retry when supplied."
      schema: {"type":"string"}
  parameters:
    Cursor:
      name: cursor
      in: query
      schema: {"type":"string","maxLength":1024}
      description: "Opaque cursor bound to the current tenant and query."
    Limit:
      name: limit
      in: query
      schema: {"type":"integer","minimum":1,"maximum":100,"default":50}
    IdempotencyKey:
      name: Idempotency-Key
      in: header
      required: true
      schema: {"type":"string","minLength":1,"maxLength":128}
    CredentialOperationHeader:
      name: Credential-Operation-Id
      in: header
      required: true
      schema: {"type":"string","format":"uuid"}
      description: "Caller-generated identifier for one issuance or recovery operation."
    CredentialOperationQuery:
      name: credentialOperationId
      in: query
      schema: {"type":"string","format":"uuid"}
      description: "Selects the operation to reconcile. Requires credential management permission."
    IfMatch:
      name: If-Match
      in: header
      required: true
      schema: {"type":"string"}
      description: "Exactly one strong entity tag returned by this resource."
  responses:
    Problem400:
      description: "Invalid input, required request key missing, or invalid header format. Field errors identify invalid values without echoing them."
      content:
        "application/problem+json":
          schema: {"$ref":"#/components/schemas/Problem"}
    Problem401:
      description: "Missing, invalid, or expired access token. Includes the applicable WWW-Authenticate challenge."
      headers:
        WWW-Authenticate:
          description: "Bearer authentication challenge."
          schema: {"type":"string"}
      content:
        "application/problem+json":
          schema: {"$ref":"#/components/schemas/Problem"}
    Problem403:
      description: "The caller lacks the required scope or operation permission."
      content:
        "application/problem+json":
          schema: {"$ref":"#/components/schemas/Problem"}
    Problem404:
      description: "No matching resource in the authenticated tenant."
      content:
        "application/problem+json":
          schema: {"$ref":"#/components/schemas/Problem"}
    Problem409:
      description: "State conflict, or request key reused with a different request or while the matching request is in progress."
      headers:
        Retry-After: {"$ref":"#/components/headers/RetryAfter"}
      content:
        "application/problem+json":
          schema: {"$ref":"#/components/schemas/Problem"}
    Problem412:
      description: "The supplied resource version is stale. Reload before attempting another change."
      content:
        "application/problem+json":
          schema: {"$ref":"#/components/schemas/Problem"}
    Problem428:
      description: "A strong If-Match resource version is required for this operation."
      content:
        "application/problem+json":
          schema: {"$ref":"#/components/schemas/Problem"}
    Problem429:
      description: "Request throttled. Use Retry-After when supplied."
      headers:
        Retry-After: {"$ref":"#/components/headers/RetryAfter"}
      content:
        "application/problem+json":
          schema: {"$ref":"#/components/schemas/Problem"}
    Problem503:
      description: "Temporarily unavailable. Use Retry-After when supplied."
      headers:
        Retry-After: {"$ref":"#/components/headers/RetryAfter"}
      content:
        "application/problem+json":
          schema: {"$ref":"#/components/schemas/Problem"}
  schemas:
    UserInput:
      type: object
      required: ["email"]
      additionalProperties: false
      properties:
        email: {"type":"string","format":"email"}
        displayName: {"type":"string"}
    User:
      type: object
      required: ["id","email","status","passwordResetRequired"]
      properties:
        id: {"type":"string","minLength":1,"maxLength":200}
        email: {"type":"string","format":"email"}
        displayName: {"type":"string"}
        status:
          type: string
          enum: ["invited","active","disabled","locked"]
        passwordResetRequired: {"type":"boolean"}
    ClientUpdate:
      type: object
      required:
        - displayName
        - redirectUris
        - postLogoutRedirectUris
        - allowedGrants
        - allowedScopeIds
        - firstParty
        - tokenEndpointAuthMethod
        - enabledFeatures
      additionalProperties: false
      properties:
        displayName: {"type":"string"}
        redirectUris:
          type: array
          items: {"type":"string","format":"uri"}
        postLogoutRedirectUris:
          type: array
          items: {"type":"string","format":"uri"}
        allowedGrants:
          type: array
          items: {"type":"string","minLength":1,"maxLength":200}
        allowedScopeIds:
          type: array
          items: {"type":"string","minLength":1,"maxLength":200}
        firstParty: {"type":"boolean"}
        tokenEndpointAuthMethod:
          type: string
          enum:
            - none
            - client_secret_basic
            - client_secret_post
            - private_key_jwt
            - tls_client_auth
            - self_signed_tls_client_auth
        enabledFeatures:
          type: array
          items:
            type: string
            enum: ["par","token_exchange","dpop","mtls"]
        jwksUri: {"type":"string","format":"uri"}
    ScopeInput:
      type: object
      required: ["name","claimNames","resourceId","consentPolicy"]
      additionalProperties: false
      properties:
        name: {"type":"string","minLength":1,"maxLength":200}
        description: {"type":"string"}
        claimNames:
          type: array
          items: {"type":"string","minLength":1,"maxLength":200}
        resourceId: {"type":"string","minLength":1,"maxLength":200}
        consentPolicy:
          type: string
          enum: ["required","skip_when_tenant_policy_allows"]
    ResourceInput:
      type: object
      required: ["name","audience","tokenFormat"]
      additionalProperties: false
      properties:
        name: {"type":"string","minLength":1,"maxLength":200}
        audience: {"type":"string","minLength":1,"maxLength":200}
        tokenFormat:
          type: string
          enum: ["jwt","jwe","opaque"]
    ProviderInput:
      type: object
      required: ["displayName","issuer","clientId","enabled"]
      additionalProperties: false
      properties:
        displayName: {"type":"string","minLength":1,"maxLength":200}
        issuer: {"type":"string","format":"uri"}
        clientId: {"type":"string","minLength":1,"maxLength":200}
        clientCredentialRef: {"type":"string","minLength":1,"maxLength":200}
        enabled: {"type":"boolean"}
    Consent:
      type: object
      required: ["id","userId","clientId","scopeIds","createdAt"]
      properties:
        id: {"type":"string","minLength":1,"maxLength":200}
        userId: {"type":"string","minLength":1,"maxLength":200}
        clientId: {"type":"string","minLength":1,"maxLength":200}
        scopeIds:
          type: array
          items: {"type":"string","minLength":1,"maxLength":200}
        createdAt: {"type":"string","format":"date-time"}
    InvitationInput:
      type: object
      required: ["email"]
      additionalProperties: false
      properties:
        email: {"type":"string","format":"email"}
        displayName: {"type":"string"}
    Invitation:
      type: object
      required: ["id","status","expiresAt"]
      properties:
        id: {"type":"string","minLength":1,"maxLength":200}
        status:
          type: string
          enum: ["pending","sent","delivery_failed","expired","used"]
        expiresAt: {"type":"string","format":"date-time"}
    SecretIssue:
      type: object
      required: ["secretId","clientSecret","credentialOperationId"]
      properties:
        secretId: {"type":"string","minLength":1,"maxLength":200}
        clientSecret: {"type":"string","description":"One-time value. Never included in reads or audit."}
        credentialOperationId: {"type":"string","format":"uuid"}
        previousSecretExpiresAt: {"type":"string","format":"date-time"}
    SecretRecoveryInput:
      type: object
      additionalProperties: false
      required: ["lostOperationId"]
      properties:
        lostOperationId: {"type":"string","format":"uuid"}
    CredentialStatus:
      type: object
      description: "Only available in authorized client details. Contains credential metadata."
      required: ["activeCredentials"]
      properties:
        activeCredentials:
          type: array
          items:
            type: object
            required: ["secretId","state"]
            properties:
              secretId: {"type":"string"}
              state: {"type":"string","enum":["current","overlap"]}
              expiresAt: {"type":"string","format":"date-time","description":"Required for an overlapping credential."}
        queriedOperation:
          type: object
          required: ["id","status","recoveryEligible"]
          properties:
            id: {"type":"string","format":"uuid"}
            status: {"type":"string","enum":["committed","not_recorded"]}
            secretId: {"type":"string","description":"Credential issued by the committed operation."}
            recoveryEligible: {"type":"boolean"}
    Problem:
      type: object
      required: ["type","title","status","code","traceId"]
      properties:
        type: {"type":"string","format":"uri-reference"}
        title: {"type":"string"}
        status: {"type":"integer","minimum":400,"maximum":599}
        code: {"type":"string","minLength":1,"maxLength":200}
        detail: {"type":"string"}
        traceId: {"type":"string","minLength":1,"maxLength":200}
        errors:
          type: array
          items:
            type: object
            required: ["field","code","message"]
            properties:
              field: {"type":"string","minLength":1,"maxLength":200}
              code: {"type":"string","minLength":1,"maxLength":200}
              message: {"type":"string"}
    ClientInput:
      type: object
      required:
        - clientId
        - clientType
        - displayName
        - redirectUris
        - postLogoutRedirectUris
        - allowedGrants
        - allowedScopeIds
        - firstParty
        - tokenEndpointAuthMethod
        - enabledFeatures
      additionalProperties: false
      properties:
        clientId: {"type":"string","minLength":1,"maxLength":200}
        clientType:
          type: string
          enum: ["public","confidential"]
        displayName: {"type":"string"}
        redirectUris:
          type: array
          items: {"type":"string","format":"uri"}
        postLogoutRedirectUris:
          type: array
          items: {"type":"string","format":"uri"}
        allowedGrants:
          type: array
          items: {"type":"string","minLength":1,"maxLength":200}
        allowedScopeIds:
          type: array
          items: {"type":"string","minLength":1,"maxLength":200}
        firstParty: {"type":"boolean"}
        tokenEndpointAuthMethod:
          type: string
          enum:
            - none
            - client_secret_basic
            - client_secret_post
            - private_key_jwt
            - tls_client_auth
            - self_signed_tls_client_auth
        enabledFeatures:
          type: array
          items:
            type: string
            enum: ["par","token_exchange","dpop","mtls"]
        jwksUri: {"type":"string","format":"uri"}
    Client:
      type: object
      required:
        - id
        - clientId
        - clientType
        - displayName
        - redirectUris
        - postLogoutRedirectUris
        - allowedGrants
        - allowedScopeIds
        - firstParty
        - tokenEndpointAuthMethod
        - enabledFeatures
      properties:
        id: {"type":"string","minLength":1,"maxLength":200}
        clientId: {"type":"string","minLength":1,"maxLength":200}
        clientType:
          type: string
          enum: ["public","confidential"]
        displayName: {"type":"string"}
        redirectUris:
          type: array
          items: {"type":"string","format":"uri"}
        postLogoutRedirectUris:
          type: array
          items: {"type":"string","format":"uri"}
        allowedGrants:
          type: array
          items: {"type":"string","minLength":1,"maxLength":200}
        allowedScopeIds:
          type: array
          items: {"type":"string","minLength":1,"maxLength":200}
        firstParty: {"type":"boolean"}
        tokenEndpointAuthMethod:
          type: string
          enum:
            - none
            - client_secret_basic
            - client_secret_post
            - private_key_jwt
            - tls_client_auth
            - self_signed_tls_client_auth
        enabledFeatures:
          type: array
          items:
            type: string
            enum: ["par","token_exchange","dpop","mtls"]
        jwksUri: {"type":"string","format":"uri"}
        credentialStatus: {"$ref":"#/components/schemas/CredentialStatus"}
    Scope:
      type: object
      required: ["id","name","claimNames","resourceId","consentPolicy"]
      properties:
        id: {"type":"string","minLength":1,"maxLength":200}
        name: {"type":"string","minLength":1,"maxLength":200}
        description: {"type":"string"}
        claimNames:
          type: array
          items: {"type":"string","minLength":1,"maxLength":200}
        resourceId: {"type":"string","minLength":1,"maxLength":200}
        consentPolicy:
          type: string
          enum: ["required","skip_when_tenant_policy_allows"]
    ApiResource:
      type: object
      required: ["id","name","audience","tokenFormat"]
      properties:
        id: {"type":"string","minLength":1,"maxLength":200}
        name: {"type":"string","minLength":1,"maxLength":200}
        audience: {"type":"string","minLength":1,"maxLength":200}
        tokenFormat:
          type: string
          enum: ["jwt","jwe","opaque"]
    Provider:
      type: object
      required: ["id","displayName","issuer","clientId","enabled"]
      properties:
        id: {"type":"string","minLength":1,"maxLength":200}
        displayName: {"type":"string","minLength":1,"maxLength":200}
        issuer: {"type":"string","format":"uri"}
        clientId: {"type":"string","minLength":1,"maxLength":200}
        enabled: {"type":"boolean"}
    UserPage:
      type: object
      required: ["items"]
      properties:
        items:
          type: array
          items: {"$ref":"#/components/schemas/User"}
        nextCursor: {"type":"string"}
    ClientPage:
      type: object
      required: ["items"]
      properties:
        items:
          type: array
          items: {"$ref":"#/components/schemas/Client"}
        nextCursor: {"type":"string"}
    ScopePage:
      type: object
      required: ["items"]
      properties:
        items:
          type: array
          items: {"$ref":"#/components/schemas/Scope"}
        nextCursor: {"type":"string"}
    ApiResourcePage:
      type: object
      required: ["items"]
      properties:
        items:
          type: array
          items: {"$ref":"#/components/schemas/ApiResource"}
        nextCursor: {"type":"string"}
    ProviderPage:
      type: object
      required: ["items"]
      properties:
        items:
          type: array
          items: {"$ref":"#/components/schemas/Provider"}
        nextCursor: {"type":"string"}
    ConsentPage:
      type: object
      required: ["items"]
      properties:
        items:
          type: array
          items: {"$ref":"#/components/schemas/Consent"}
        nextCursor: {"type":"string"}
    UserUpdate:
      type: object
      additionalProperties: false
      required: ["displayName"]
      properties:
        displayName: {"type":"string"}
```

[HTTP preconditions](https://www.rfc-editor.org/rfc/rfc9110.html#section-13.1.1) · [Precondition and throttling status codes](https://www.rfc-editor.org/rfc/rfc6585.html) · [HTTP Problem Details](https://www.rfc-editor.org/rfc/rfc9457.html) · [Microsoft .NET HTTP resilience guidance](https://learn.microsoft.com/en-us/dotnet/core/resilience/http-resilience)

## C03 · API validation package

```yaml
contract: ApiValidation
input:
  credential: OAuthAccessToken
  expectedAudience: AudienceId
  tenantBinding: AuthenticatedManagementTenant | TrustedResourceTenant
  expectedTenantId: TenantId when tenantBinding is TrustedResourceTenant
  requiredScopes: ScopeName[]
  senderProof: optional DPoP proof or trusted transport certificate context
output:
  success: {tenantId: TenantId, subject: OpaqueSubject, scopes: ScopeName[], actor: OptionalOpaqueActor}
  failure: [invalid_token, token_inactive, tenant_mismatch, insufficient_scope, validation_unavailable]
```

Configuration pins issuer and expected audience. Validate signed JWTs offline using issuer keys. Apply configured decryption for JWE and authenticate live introspection for opaque access tokens. Fail closed when required verification is unavailable. Derive a management tenant only from the validated claim. An independently scoped resource API supplies the expected tenant from trusted resource context. The caller applies operation permissions and verifies resource ownership after validation. Never return credentials in errors or log fields.

## C04 · Tenant routing, client metadata, and session interfaces

```yaml
contract: SharedRuntime
operations:
  resolveTenant:
    input: [OptionalAppHint, OptionalEmailDomain, OptionalOrganizationSlug]
    output: [ResolvedTenantContext, organization_needed, unavailable]
  authorizeMembership:
    input: [ResolvedTenantContext, UserSubject]
    output: [TenantMembership, membership_denied]
  routeForTenant:
    input: [AuthorizedTenantContext]
    output: [InternalStorageRoute, tenant_unavailable, route_unavailable]
  getClientPolicy:
    input: [TenantId, ClientId]
    output: [ClientPolicy, not_found]
  readSession:
    input: [TenantId, SessionId, SubjectId]
    output: [SessionContext, not_found, expired, dependency_unavailable]
```

Only Tenant resolves storage routes. Callers receive opaque internal route handles, and individual users and client registrations may share identifiers across tenants. ClientPolicy carries separate exact redirect lists, allowed grants and scopes, and tenant-specific consent and client-authentication policy. Session lookup binds tenant, session, and subject. Public discovery failures use neutral wording. These read interfaces do not change tenant state.

## C05 · Account, consent, and provider operations

```yaml
contract: AccountAdministration
context: {tenantId: TenantId, principal: AuthorizedPrincipal, correlationId: TraceId}
operations:
  manageUser:
    input: [context, UserCommand, OptionalExpectedVersion]
    output: [UserResult, invalid_fields, not_found, denied, version_conflict]
    commands: [create, update_profile, disable, enable, unlock, require_password_reset, delete]
  invite:
    input: [context, InviteData, RequestIdentity]
    output: [InvitationReceipt, invalid_fields, denied, state_conflict]
  configureIdentityProvider:
    input: [context, ProviderCommand, OptionalExpectedVersion]
    output: [ProviderMetadata, invalid_fields, not_found, denied, version_conflict]
  revokeGrant:
    input: [context, GrantId, OptionalExpectedVersion]
    output: [revoked, not_found, denied, version_conflict]
  revokeOwnSession:
    input: [context, SessionId]
    output: [revoked, not_found, denied]
  completeVerifiedAccountAction:
    input: [TenantId, ActionBoundProof, ActionPayload]
    output: [completed, invalid_or_expired_proof, invalid_fields, unavailable]
```

Administration resolves caller permissions before invoking these interfaces. Identity checks the tenant and resource again at the data boundary. Grant and session revocation update the Authorization store. Session revocation affects the linked refresh family and leaves unrelated sessions intact. User email changes require the approved confirmations. Invitation and reset actions use expiry, single-use proofs, and safe delivery retries. The provider adapter loads credentials by tenant-bound vault reference.

## C06 · Federation and messaging adapters

```yaml
contract: ExternalProviderAdapters
federation:
  mechanism: OIDC discovery, authorization code callback, token exchange, published keys
  input: [TenantProviderConfig, BoundSignInRequest]
  output: [ValidatedExternalPrincipal, provider_denied, invalid_callback, provider_unavailable, outbound_destination_denied]
  identityBinding: [TenantId, ValidatedProviderIssuer, ExternalSubject]
outboundFetch:
  input: [TenantId, ApprovedIntegration, HttpsDestination, FetchPurpose]
  purposes: [provider_metadata, provider_token, provider_userinfo, provider_jwks, client_jwks]
  output: [BoundedResponse, outbound_destination_denied, dependency_unavailable]
delivery:
  mechanism: Replaceable email and SMS adapter
  input: [TenantId, TemplateId, Recipient, ExpiringActionLink, DeliveryId]
  output: [accepted, permanent_rejection, transient_failure]
  repeatIdentity: DeliveryId
```

Tenant configuration selects the trusted OIDC provider. Validate callback binding, issuer and audience before linking or provisioning an account. The configured SAML bridge and external directories integrate through OIDC. Transfer only delivery data needed by the approved provider, and exclude recipient details and raw links from diagnostics. Bounded retry applies to adapters with documented replay-safe delivery or to attempts known to have been rejected before acceptance. Surface ambiguous delivery for reconciliation. [OpenID Connect Core](https://openid.net/specs/openid-connect-core-1_0.html)

### Outbound destination policy

Use one deployment-controlled HTTPS policy for tenant-configured federation and client key retrieval. Validate the configured hostname, scheme, port, and intended use before accepting it. Apply the same checks to endpoints returned by discovery and on every refresh. Verify TLS certificates for the approved hostname and require discovery's issuer to match the configured issuer exactly. Only fetch a client's keys from its approved registration. Treat URLs supplied in tokens as untrusted input.

Resolve each allowed hostname and check its addresses against the deployment's egress policy. Connect only to an address validated for that request while retaining hostname validation for TLS. Reject redirects from server-side provider and key requests. Send provider client credentials only to the approved token endpoint and fetch metadata and keys without credentials. Public provider access excludes private, loopback, link-local, cloud metadata, and other reserved destinations. A self-hosted operator can explicitly allow a tenant's internal integration using the exact hostname and port and its approved private network range. Loopback, link-local, and metadata destinations remain blocked. Apply the same restrictions at the network boundary. Bound connection time, response size, and retries. [OWASP outbound request guidance](https://cheatsheetseries.owasp.org/cheatsheets/Server_Side_Request_Forgery_Prevention_Cheat_Sheet.html) · [OIDC discovery validation](https://openid.net/specs/openid-connect-discovery-1_0.html#ProviderConfigurationValidation) · [JWT security BCP](https://www.rfc-editor.org/rfc/rfc8725.html#section-3.10)

## C07 · Client and resource policies

```yaml
contract: ClientAndResourcePolicy
context: {tenantId: TenantId, principal: AuthorizedPrincipal, correlationId: TraceId}
operations:
  writeRegistration:
    input: [context, RegistrationCommand, OptionalExpectedVersion, OptionalRequestIdentity]
    output: [ClientMetadata, invalid_fields, not_found, denied, version_conflict, state_conflict]
  changeScopeOrResource:
    input: [context, ScopeOrResourceCommand, OptionalExpectedVersion, OptionalRequestIdentity]
    output: [ScopeOrResourceMetadata, invalid_fields, not_found, denied, version_conflict, state_conflict]
  rotateClientCredential:
    input: [context, ClientId, ExpectedVersion, CredentialOperationId]
    output: [OneTimeSecretAndOverlapDeadline, not_found, denied, version_conflict, already_recorded, unavailable]
  readCredentialStatus:
    input: [context, ClientId, OptionalCredentialOperationId]
    output: [CredentialMetadata, not_found, denied]
  recoverClientCredential:
    input: [context, ClientId, ExpectedVersion, CredentialOperationId, LostOperationId]
    output: [OneTimeSecretAndOverlapDeadline, not_found, denied, version_conflict, state_conflict, already_recorded, unavailable]
```

ClientRegistry validates exact URI entries, client type, granted scope references, and enabled grant features within the authorized tenant. Use the outbound destination policy in C06 for configured client JWKS URLs. Authorization applies the persisted policy during issuance. Credential issuance and recovery follow C02's operation identity and overlap rules. Configuration and credential operations submit sanitized audit events.

## C08 · Employee tenant support

```yaml
contract: EmployeeSupport
tokenEndpoint: /connect/token
grantType: "urn:ietf:params:oauth:grant-type:token-exchange"
request:
  client: AuthenticatedInternalEmployeePortal
  subject_token: ValidatedEmployeeAccessToken
  subject_token_type: "urn:ietf:params:oauth:token-type:access_token"
  target_tenant_id: TenantId
  audience: InternalTenantOperationsAudience
  scope: EmployeeSupportScope
success:
  body:
    access_token: SupportAccessToken
    token_type: Bearer
    expires_in: 600
    issued_token_type: "urn:ietf:params:oauth:token-type:access_token"
  tokenClaims:
    sub: CredentiallessLocalSupportSubject
    act: {sub: OpaqueEmployeeActor}
    tenant_id: TenantId
    aud: InternalTenantOperationsAudience
    scope: EmployeeSupportScope
failure: [invalid_client, invalid_grant, invalid_target, invalid_scope]
tenantOperation:
  input: [ValidatedSupportPrincipal, TargetTenant, RequestedOperation]
  output: [authorized, denied]
```

Authorization confirms the employee's current platform permissions and resolves the local support user server-side. The exchange issues an access token for ten minutes without a refresh token. Use C03 for access-token validation and require the expected internal audience, support scope, employee actor, matching tenant, and permitted action at the support handler. Credentialless support subjects are available only through this exchange. General token exchange cannot use the support audience or select a support subject. Tenant records store the local subject in CreatedBy. The central request record and Tier 2 action event use the opaque employee actor and affected tenant and exclude raw tokens. A user or service token accepted at the tenant API cannot authorize a support-only operation. [OAuth 2.0 Token Exchange](https://www.rfc-editor.org/rfc/rfc8693.html)

## C09 · Personal-data requests and Authorization storage

```yaml
contract: AuthorizationSubjectData
authority:
  input: [VerifiedPrivacyRequestId, AuthorizedTenantId, AuthorizedSubjectId]
  binding: Exact tenant and subject across all persisted grants and token records
operations:
  exportForSubject:
    input: [authority, OptionalCursor]
    output: [MinimizedAuthorizationRecordPage, denied, unavailable]
  eraseForSubject:
    input: [authority, ApprovedRetentionPolicy]
    output: [ErasureResult, denied, retryable_failure, recovery_required]
  persistUserBoundRecords:
    input: [AuthorizedTenantId, AuthorizedSubjectId, UserBoundGrantOrTokenMetadata]
    output: [stored, denied, unavailable]
```

U1 provides the shared Authorization store and contract. U2 owns request verification, export and erasure coordination, including Identity records. The export projection contains permitted metadata and omits raw credentials. U3 persists user-bound OAuth records through the same tenant and subject binding and verifies coverage with contract fixtures. Each erasure step can be retried using the request identifier. Report completion after all required stores finish or the approved policy accounts for retained records. U6 verifies coverage across supported account and OAuth flows and checks isolation with matching identifiers in a second tenant.

## C10 · Tier 2 audit submission

```yaml
contract: SubmitAuditEvent
input:
  required:
    eventId: OpaqueEventId
    scope: platform | tenant
    eventType: ApprovedEventType
    outcome: ApprovedOutcome
    timestamp: UTCInstant
    traceId: OpenTelemetryTraceId
  conditional:
    targetTenantId: OpaqueTenantId for tenant-scoped events
    actorUserId: OpaqueActorId when known and applicable
    authMethod: ApprovedAuthenticationMethod for authentication events
    safeReasonCode: ApprovedReasonCode for authentication events
    crudAction: ApprovedCrudAction for administrative CRUD
    objectType: ApprovedObjectType for administrative CRUD
    objectId: OpaqueObjectId for administrative CRUD when available
result: [accepted, retryable_failure, invalid_event]
deliveryIdentity: eventId
```

Administration and ServiceOperations submit sanitized events. Audit owns the allow-listed event schema and rejects payloads outside it. Platform-wide events omit the target tenant. Unknown sign-in attempts omit the actor identifier and raw entered identity. Employee support actions include the tenant and opaque employee actor. Credentials, names, emails, raw usernames, IP addresses and user agents stay out of Tier 2. A retry retains the stable event ID; interrupted delivery is recoverable or surfaced.

## C11 · Observability export and authorized log access

```yaml
contract: ObservabilityExport
transport: OTLP via configured authenticated collector endpoint
signals:
  logs:
    request_access: {tier: 1, fields: ApprovedAccessMetadataWithRedactedUrls, access: restricted}
    audit: {tier: 2, schema: C10, storage: immutable_after_acceptance}
    diagnostics: {tier: 3, fields: SanitizedClassificationAndOutcome}
    correlation: [timestamp, traceId]
  traces_and_metrics:
    tier: 4
    correlation: Trace context and supported exemplars
delivery:
  input: [SignalBatch, CollectorConfiguration]
  output: [accepted, partial_success, retryable_failure, permanent_failure]
authorizedLogSurfaces: [observability_platform]
```

Honor OTLP delivery guidance. Surface partial rejection counts and delivery failures for recovery. A partial-success reply does not trigger retransmission of that request. Retain stable Tier 2 event IDs. The detailed receiver deduplication and per-event reconciliation design for ambiguous acknowledgements and partial rejections is deferred for possible post-v1 work. Keep sensitive access fields in restricted Tier 1 data, and keep trace IDs out of metric labels. The observability platform is the sole place for authorized viewing, search, and export across all three log streams. [OTLP specification](https://opentelemetry.io/docs/specs/otlp/#partial-success)

## C12 · Database migration and pruning

```yaml
contract: SchemaOperations
ownerArtifact:
  fields: [ComponentId, MigrationId, PredecessorVersion, TargetVersion, CompatibleHostVersion, IntegrityDigest]
  targets: [catalog, pooled_database, active_dedicated_database]
migrationRun:
  input: [MigrationRunId, TargetRoute, VersionedMigrationManifest]
  outcome: [completed, already_applied, incompatible, resumable_failure, recovery_required]
prune:
  input: [PruneRunId, AuthorizedActiveTargetSet, RetentionCutoff]
  outcome: [completed, partial_failure, retryable_failure]
```

U5 consumes schema artifacts from owning units through the separate migration executable. The operator creates the backup under the SOP before starting migration. Backup verification is an operational responsibility. The executable verifies current schema version, manifest integrity and host compatibility before changing a target and persists the outcome per target and migration. Resume only unfinished work. Verify version parity and rollback or restore behavior in release rehearsal. The in-host pruning operation resolves active routes, applies expiry and retention boundaries, and preserves unexpired records. U4 tenant storage-tier moves use tenant routing and authorized cutover; schema upgrades follow this separate contract. [U5 backup decision](../../construction/u5-migration-and-observability/functional-design/functional-design-questions.md)

## C13 · Cross-replica host continuity

```yaml
contract: ReplicaSession
inputs:
  deployment: [ApplicationDiscriminator, SharedPersistentDataProtectionKeyRing, SharedRedisSessionConfiguration]
  request: [ProtectedSessionCookie, ExpectedHostConfiguration]
output: [ValidatedSession, expired, invalid, session_store_unavailable]
verification:
  producer: U1
  integration: U6
  acceptance: Existing session is accepted by a remaining replica after the first replica stops
```

Replicas of the same deployment share the Data Protection key ring and Redis-backed session state. Isolate different environments and use configuration for their keys and stores. Apply normal expiry checks on every replica and fail closed if required session validation is unavailable. Issuer signing keys and token verification follow C01 and C03. [ASP.NET Core web farm guidance](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/web-farm?view=aspnetcore-10.0)

## C14 · Packaging and verification handoff

```yaml
contract: ReleaseInputs
inputs:
  application: [IdentityServerExecutable, RuntimeVersion, BuildRevision]
  migration: [MigrationExecutable, VersionedMigrationManifest, CompatibleHostVersion]
  verification: [SampleClient, SampleApi, FixtureConfiguration, ExpectedAcceptanceResults]
outputs:
  packages: [VersionedIdentityServerImage, VersionedMigrationArtifact]
  evidence: [ArtifactDigests, CompatibilityResult, TestResults, ConformanceAndSecurityEvidence]
failure: [missing_input, version_mismatch, verification_failed]
```

U6 binds evidence to the exact application and migration artifacts. Release checks exercise tenant isolation, privacy operations, replica continuity and key rotation, and operational recovery against the assembled system. Sample clients remain verification fixtures. Deployment stays on hold pending the release promotion decision.

## C15 · Restricted infrastructure probes

Probes report only coarse liveness and readiness. Readiness checks the service's critical runtime dependencies. Infrastructure controls limit access to the internal probe surface.

```yaml
openapi: "3.1.0"
info:
  title: "Identity Server infrastructure probes"
  version: "1.0.0"
  description: "Deploy on the internal probe surface. Responses expose only coarse service status."
servers:
  - {"url":"https://identity-internal.example.test"}
paths:
  "/health/live":
    get:
      operationId: getLiveness
      summary: "Liveness probe for infrastructure"
      responses:
        "200":
          description: "Liveness check passed."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ProbeStatus"}
        "503":
          description: "Liveness check failed."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ProbeStatus"}
  "/health/ready":
    get:
      operationId: getReadiness
      summary: "Readiness probe for infrastructure"
      responses:
        "200":
          description: "Readiness check passed."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ProbeStatus"}
        "503":
          description: "Readiness check failed."
          content:
            "application/json":
              schema: {"$ref":"#/components/schemas/ProbeStatus"}
components:
  schemas:
    ProbeStatus:
      type: object
      required: ["status"]
      properties:
        status:
          type: string
          enum: ["healthy","unavailable"]
```

## Contract ownership and change rules

- Provider component owners maintain their contract and corresponding tests. A consumer verifies required behavior against the same contract with fixtures where the provider is not part of the current unit.
- Preserve existing fields and meanings. Producers may add optional output fields and consumers ignore unknown output fields. Request validators accept the documented inputs for the negotiated contract version.
- Agree breaking changes with affected consumers before rollout. Version breaking management API changes under a new major path. Protocol changes follow the relevant published standard and discovery. Changes to audit and migration formats require compatibility with collectors and the deployed host.

## Open questions

| Contract | Question | Blocks |
|---|---|---|
| C02 | Set the initial documented idempotency replay window alongside the persistence and retention design. | Final client retry guidance and idempotency acceptance tests for U4. |
| C11 | Select the observability platform and confirm its immutable Audit storage and permitted access configuration. | Production observability verification in U5 and release evidence in U6. |
| C13 | Select deployment-specific key storage and Redis availability settings. | Infrastructure configuration and the production-shaped U6 failover rehearsal. |

## Sources

- [Approved unit definitions](../units-generation/unit-of-work.md)
- [Approved dependency map](../units-generation/unit-of-work-dependency.md)
- [Domain components](../domain-design/components.md)
- [Approved requirements](../requirements-analysis/requirements.md)
- [Confirmed Contract Design decisions](contract-design-questions.md)
