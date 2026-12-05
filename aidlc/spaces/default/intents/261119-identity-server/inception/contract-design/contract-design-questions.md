# Contract Design Questions

The approved [unit definitions](../units-generation/unit-of-work.md) and [component design](../domain-design/components.md) place the issuer, account UI, administration portal, and management API in the same Identity Server application. Internal capabilities use in-process interfaces owned by the provider component. External consumers use OAuth and OpenID Connect, the tenant management API, or the approved API validation package or middleware. Global tenant lifecycle actions stay in the employee portal, and all log viewing, search, and export stay in the observability platform.

## Q1. How should tenant management API callers identify the tenant they are acting on?

A. Put the target tenant ID in the URL. Resolve it on the server and verify it matches the tenant in the validated access token before authorizing the operation. This makes the target explicit in an integration (Suggested).
B. Derive the target tenant entirely from the validated access token. Use tenant-relative APIs with no tenant selector in the URL.
X. Other (please specify)

[Answer]: B. Use tenant-relative management URLs and derive the tenant context from the validated OAuth access token's `tenant_id` claim. A separate tenant header is unnecessary for this API. Require the management API audience, the `tenant-admin` scope, and the operation permission. Restrict resource lookups and writes to the token's tenant.

**Recorded:** 2026-11-21T13:04:19Z. **Mode:** chat. **Source:** message 455674dd.

## Q2. How should we version the tenant management API and describe errors?

A. Put a version in management API URLs from the start, such as `/api/v1`. Keep compatible changes within the version and use a new version for breaking changes. Return a consistent machine-readable error body, with field errors for invalid input. OAuth and OpenID Connect keep their protocol-specific behavior (Suggested).
B. Publish management API URLs without a version prefix initially. Use the same structured errors and introduce a versioned surface when a breaking change is needed.
X. Other (please specify)

[Answer]: A. Start the management API at `/api/v1`, preserve compatible changes in that version, and use a new version for breaking changes. Use stable structured errors with field-specific validation details. Preserve the OAuth and OpenID Connect protocol contracts.

**Recorded:** 2026-11-21T13:04:19Z. **Mode:** chat. **Source:** message 455674dd.

## Q3. How should integrations recover if a write times out and the outcome is unknown?

A. Document which operations are safe to retry. For other writes, such as creating a client registration, check the result before submitting again. This keeps the initial API smaller (Suggested).
B. Also support a caller-provided idempotency key for selected create operations. Repeating the same request with the same key returns the previous outcome without creating another record.
X. Other (please specify)

[Answer]: B. Support idempotency keys and concurrency tokens for writes. Use bounded retries with backoff, jitter, and circuit breaking to limit retry storms. Use a Polly-based .NET HTTP resilience policy for supported outbound calls.

**Recorded:** 2026-11-21T13:04:19Z. **Mode:** chat. **Source:** message 455674dd.

**Proposed contract details.** Interpret the concurrency token as a resource `ETag` checked through `If-Match` on updates and deletes. Apply `Idempotency-Key` to create and command endpoints that explicitly support replay. A retry preserves the same key and request. Retry only documented transient failures on operations that are safe to repeat, with one retry policy per call, a total timeout, and a small attempt limit. Honor the server's `Retry-After` guidance within the retry budget.

**Confirmed:** 2026-11-21T13:08:59Z. **Mode:** chat. **Source:** message 206eb7cb.
