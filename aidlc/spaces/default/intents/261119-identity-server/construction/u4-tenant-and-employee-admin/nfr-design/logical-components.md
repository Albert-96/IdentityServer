# Logical components

- **NFR7.1** Extend the shared .NET 11 host. Catalog owns lifecycle, routing and move state. Tenant data owns commit fencing and scoped records. Employee administration owns bootstrap and employee grants. Reuse OpenIddict, ASP.NET Core Identity, EF Core, Redis and OpenTelemetry through shared boundaries.
- **NFR7.2** Exercise tenant isolation, mutation denial, duplicate operations, blocked and stale routes, cutover recovery and C10 retry in local unit and integration suites. Use two replica instances where available and preserve analyzers, scans and protocol conformance evidence.
- **NFR8.1** Verify keyboard navigation, labels, focus and live status for all affected administration flows against WCAG 2.2 AA.
- **NFR10.1** Time client onboarding from registration to first successful token without deploy. Measure sign-in success and security finding age against the approved inception targets.

[Stack decisions](../nfr-requirements/tech-stack-decisions.md)
