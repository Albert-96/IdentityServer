# Logical components

Use the [stack requirements](../nfr-requirements/tech-stack-decisions.md) and [approved unit baseline](../../../inception/units-generation/unit-of-work.md).

- **NFR7.1** Use the repository’s shared .NET 11 target and verify the pinned SDK, OpenIddict, EF Core, migration tooling and release image together. The later approved unit baseline supersedes the NFR requirements draft’s .NET 10 entry.
- **NFR7.2** Assign the OpenIddict host grant orchestration, the authorization store durable state and tenant scoping, Redis replay and session coordination, the vault key custody and the resource adapter protected-resource validation. Verify boundaries with unit and integration cases, protocol conformance and CI scans. Redis failure closes proof-dependent operations and SQL failure closes issuance requiring a state commit.
- **NFR8.1** Verify keyboard navigation, focus, labels and status announcements on device approval and any affected sign-in flows against WCAG 2.2 AA.
- **NFR10.1** Time client onboarding through registration and first token without deploy. Measure valid sign-in success separately from user errors and track high and critical findings against the 14-day target.
