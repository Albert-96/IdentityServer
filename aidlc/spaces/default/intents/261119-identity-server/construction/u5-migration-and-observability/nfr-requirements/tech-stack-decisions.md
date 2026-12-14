# Technology stack decisions

- **NFR7.1** Use the shared .NET 11 host, a separate .NET migration executable, EF Core and SQL Server for durable state, and configured OpenTelemetry OTLP delivery. Apply standard test-after ordering, analyzers, dependency and image scans, and release conformance checks.
- **NFR10.1** Verify migration and observability background work preserves the inherited client onboarding and valid sign-in targets and surfaces overdue high and critical findings.
