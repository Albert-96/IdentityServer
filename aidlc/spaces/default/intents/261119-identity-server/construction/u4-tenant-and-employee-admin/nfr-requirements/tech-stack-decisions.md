# Technology stack decisions

- **NFR7.1** Extend the shared .NET 11 host with the repository’s ASP.NET Core, OpenIddict, Identity, EF Core, SQL Server, Redis and OpenTelemetry stack. Use shared tenant routing and documented runtime pins.
- **NFR7.2** Test each implemented layer before release, including positive authorization, cross-tenant denial, stale versions, interrupted moves, rollback and audit delivery. Run the existing analyzer and dependency scanning checks.
- **NFR8.1** Verify accessible keyboard navigation, validation feedback, focus and status announcements on changed administration screens to WCAG 2.2 AA.
- **NFR10.1** Validate client onboarding in under 15 minutes without deploy and report sign-in success and overdue high or critical findings against the approved product thresholds.
