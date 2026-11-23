# Browser Sign-in Observability Design

- **NFR5.1.** Emit three separate log categories through OpenTelemetry. Tier 1 has restricted access fields and redacted route templates and query metadata. Tier 2 uses the shared audit schema, stable event IDs and opaque attribution. Tier 3 carries a safe diagnostic classification and outcome. Verify redaction before export, including encoded sensitive values.
- **NFR5.2.** Trace the server request through route resolution, client lookup, credential check, issuance and API validation. Attach trace identifiers to logs and use supported exemplars with metrics. Application metrics use bounded labels such as endpoint category and outcome. No credential or raw identity enters a signal.
- **NFR5.3.** Send control signals for failed sign-ins, token errors, and expiring keys. Publish coarse liveness and readiness on the restricted infrastructure boundary. Surface partial OTLP rejection counts and transport failures with correlation, leaving recovery and platform setup to the defined operations work. Detailed receiver deduplication and per-event recovery are accepted v1 deferrals.

The operations dashboard should show p95 sign-in and token timing, end-to-end synthetic availability, probe and dependency health, and sanitized failure counts. Authorized viewing, search and export are provided through the observability platform.

## Sources

- [Performance requirements](../nfr-requirements/performance-requirements.md)
- [Security requirements](../nfr-requirements/security-requirements.md)
- [Scalability requirements](../nfr-requirements/scalability-requirements.md)
- [Reliability requirements](../nfr-requirements/reliability-requirements.md)
- [Observability requirements](../nfr-requirements/observability-requirements.md)
- [Stack and test decisions](../nfr-requirements/tech-stack-decisions.md)
- [Functional specification](../functional-design/functional-spec.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
