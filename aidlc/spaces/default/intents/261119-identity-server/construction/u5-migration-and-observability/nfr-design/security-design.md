# Security design

- **NFR1.1** Use separate migration, application and collector identities. Enforce observability storage access per stream, including when filtering by trace ID. Test unprivileged correlation cannot retrieve Tier 1.
- **NFR1.2** Validate target identity, manifest digest and supported schema versions before applying DDL. Keep endpoint TLS and credentials external. Include applicable security controls and independent penetration testing in release evidence.
- **NFR6.1** Load separate production retention settings for Tier 1, Tier 2 and Tier 3. At release qualification compare them with the receiving storage's effective policies and verify expiry by stream. Apply retention to accepted storage records. Pending or unresolved delivery evidence is governed separately and remains recoverable until reconciled.
- **NFR6.2** Redact URL components before export, allowing only safe route and query values. Test encoded variants. Tier 1 alone includes IP and user agent, and uses restricted storage and regional placement where specified.

[Security requirements](../nfr-requirements/security-requirements.md) · [Functional specification](../functional-design/functional-spec.md) · [Shared contracts](../../../inception/contract-design/contract-summary.md)
