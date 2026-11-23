# Practices Discovery Evidence

## Sources

- The workflow state records Greenfield and Classic.
- The five matching sections of `aidlc/spaces/default/memory/org.md` supply the suggested defaults.
- The active-space team and project memory contain no affirmed practices for these sections.
- `Identity Server (OpenIddict) PRD.md` §§8–10 supply context on testing, .NET, and the deployment environments.

## Interview Decisions

- Q1. Use short-lived branches and squash-merge into `main`.
- Q2. Break the PRD into thin slices and build and verify a thin end-to-end slice first.
- Q3. Implement each testable layer, then write and run its tests.
- Q4. Hold deployment pending a team decision on release promotion practices.
- Q5. Use idiomatic C# and check style in CI with .NET analyzers and repository settings.

## Open Decisions

The first slice's scope and release promotion practices remain open.
