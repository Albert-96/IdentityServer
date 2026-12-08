# Technology stack decisions

- **NFR7.1** Extend the repository’s .NET 10, ASP.NET Core and OpenIddict stack using existing package versions. Use ASP.NET Core Identity for the existing user/session boundary, tenant-aware EF Core and SQL Server for durable state, and existing Redis and shared Data Protection patterns for cross-replica operation. Evaluate native OpenIddict support for each grant before specifying extension points.
- **NFR7.2** Add per-flow unit and integration coverage after implementing each layer. Require OpenID conformance before launch, .NET analyzers, dependency and container scanning in CI.
- **NFR8.1** Verify WCAG 2.2 AA for U3 browser interactions, including device approval and any changed sign-in screens.
- **NFR10.1** Validate the inception success targets of onboarding a client in under 15 minutes without deploy and at least 99% valid sign-in success excluding user errors. Verify critical and high findings are tracked against the 14-day target.
