# Security requirements

- **NFR1.1** Require separate least-privilege credentials for the migration job, in-host pruning and collector. Verify that routine host credentials cannot apply migrations and that only explicitly cleared operators can retrieve Tier 1 records, including through trace correlation.
- **NFR1.2** Validate manifest integrity, target identity and compatible schema range before mutation. Verify TLS and secret-store configuration, applicable ASVS Level 2 controls, and release penetration-test evidence.
- **NFR6.1** Require operators to configure positive retention durations separately for production request logs, audit events and diagnostics. Verify production admission rejects missing, invalid or shared fallback settings, and storage enforces the selected per-stream lifetimes.
- **NFR6.2** Redact sensitive URL path and query data, including encoded forms, before delivery. Tier 2 and Tier 3 exclude IP addresses, user agents, credentials and personal fields. Verify restricted Tier 1 access and regional placement where required.

[Functional rules](../functional-design/rules.md) · [Contracts C10–C14](../../../inception/contract-design/contract-summary.md)
