# Security requirements

These requirements derive from the [functional specification](../functional-design/functional-spec.md), [issuance and policy rules](../functional-design/rules.md), and [inception requirements](../../inception/requirements-analysis/requirements.md).

- **NFR1.1** Require exact registered redirect matching, authorization code PKCE with S256, HTTPS/HSTS, applicable cookie and CSRF protections, and suppression of unsupported grants. Apply client, tenant and endpoint rate limits to token grants and device polling. Verify secure failure and tenant isolation by grant.
- **NFR1.2** Demonstrate one-time code and device redemption and atomic refresh rotation across replicas. Bind session grants to an active session and client, tenant, subject and proof key as applicable. Retain the functional design’s 10-second duplicate handling for verification.
- **NFR1.3** Verify DPoP proof validity and token/key binding and enforce replay rejection atomically across replicas during the proof acceptance window. Reject proof-bound issuance or use if the required replay check cannot complete.
- **NFR1.4** Establish client credentials identity from validated tenant-scoped client registration, and require explicit audience and scope policy for exchange. Verify that support exchange has its own authorization and cannot be reached through an ordinary exchange policy.
- **NFR1.5** Persist C09-compatible subject-to-authorization linkage before exposing issuance success for covered user grants. Demonstrate idempotent and client-scoped revocation, plus durable tenant-bound device approval and grant consumption across replicas and restarts.
- **NFR1.6** Use vault-backed secrets and signing materials with restricted access. Verify applicable RFC 9700 and ASVS Level 2 controls and complete independent penetration testing before launch.
- **NFR6.1** Minimize persisted claims, maintain documented retention by data class, and exercise conditional regional placement for dedicated tenants. Redact raw tokens, credentials and proof material from diagnostics.
