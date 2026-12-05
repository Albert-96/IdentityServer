# Browser Sign-in Technology and Verification Decisions

The approved product ships a single ASP.NET Core application on .NET 11. Use OpenIddict's ASP.NET Core integration and ASP.NET Core Identity, EF Core with SQL Server, Redis for shared sessions, and OpenTelemetry. Serve the built Angular product UI from the same application. Use PrimeNG v21 components and directives for all UI controls. The sample app stays a confidential server-rendered protocol fixture. The schema migration job remains independently executable.

Use the stable OpenIddict 7.9 package family and EF Core SQL Server 11 as the initial compatibility candidates. Validate restore, provider compatibility, basic migration and browser flow before pinning the package graph and image. Candidate versions are documented from vendor package metadata and are not results of a local build. [OpenIddict ASP.NET Core integration](https://documentation.openiddict.com/integrations/aspnet-core) · [EF Core SQL Server package](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.SqlServer/11.0.0) · [PrimeNG v21](https://v21.primeng.org/)

| ID | Requirement | Verification |
|---|---|---|
| NFR7.1 | Verify U1 with unit, integration and browser-to-API checks. Run C# .NET analyzers and plan dependency and container scans before release. Follow the approved layer-by-layer test-after order. | Record exact commands and results by layer. Test the real positive sign-in and wrong-tenant/PKCE paths, and capture the conformance evidence in the release work. |
| NFR8.1 | Implement U1 sign-in and discovery screens to WCAG 2.2 AA targets with accessible labels, keyboard operation, visible focus, field errors and announced progress. | Run automated accessibility checks and manually exercise the relevant keyboard, focus, contrast and screen-reader cases at desktop and narrow widths. |
| NFR10.1 | Measure client onboarding in under 15 minutes without deploy and at least 99% valid sign-in success excluding user errors. Track high and critical vulnerability remediation against 14 days. | U1 captures fixture-based onboarding and successful-flow evidence. U6 measures the approved launch indicators and records vulnerability ages on the release candidate. |

## Sources

- [Inception requirements](../../../inception/requirements-analysis/requirements.md)
- [U1 functional specification](../functional-design/functional-spec.md)
- [U1 business rules](../functional-design/rules.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
