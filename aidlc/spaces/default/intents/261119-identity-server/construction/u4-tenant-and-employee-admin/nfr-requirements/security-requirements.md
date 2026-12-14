# Security requirements

- **NFR1.1** Validate role, subject kind, operation, tenant and required API scope at each administrative boundary. Test cross-tenant requests, read-only mutations, tenant API attempts at platform operations, and delegation above the caller’s authority.
- **NFR1.2** Verify exactly three existing verified product-company identities are bound atomically by restricted initial maintenance. Test duplicate, unverified, inactive and wrong-tenant accounts, same-roster retries and conflicting-roster rejection. Subsequent roots require restricted maintenance.
- **NFR1.3** Bind support exchange to the authenticated employee portal client and validated employee subject credential. Recheck the current platform permission and resolve the tenant-local support subject server-side. Verify general exchange cannot mint these tokens. Enforce the 10-minute lifetime and deny refresh, wrong tenant, wrong audience, missing actor or scope and unauthorized actions.
- **NFR1.4** Apply discovery and outbound trust controls to provider configuration. Store secrets in a vault. Verify applicable ASVS Level 2 and RFC 9700 controls before release.
- **NFR6.1** Minimize stored and emitted data. Test that support history excludes raw tokens and tenant records attribute changes to the tenant-local support subject. Verify regional placement and documented retention where applicable.

Use the [functional rules](../functional-design/rules.md) and [shared contracts](../../../inception/contract-design/contract-summary.md).
