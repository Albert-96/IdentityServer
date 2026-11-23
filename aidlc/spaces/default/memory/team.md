# Team-Level Rules

> This team's affirmed practices and corrections. Loaded after `org.md` as
> strict-additive guidance.
> Populated by the practices-discovery affirmation gate. Edit at the gate,
> not directly.

## Way of Working

- **Integration branch**: main
- We work on short-lived branches and squash-merge changes into `main`.

## Walking Skeleton

- We split the PRD into thin slices and work through them in order. We build and verify a thin end-to-end slice first to prove the components connect.

## Testing Posture

- **Methodology**: test-after
- **Ordering**: Implement each applicable testable layer, then write and run that layer's tests.
- **Methodology evidence**: The team selected test-after per layer during the interview.
- The PRD calls for unit and integration tests for every flow, OpenID conformance before launch, and dependency and container scanning in CI.

## Guard Policy

<!-- Affirmed by the team. Mode: strict, relaxed, or off. Strict here holds for every intent, whatever one person asks in chat; relaxed or off here applies to every intent whose policy came from its scope, unless project.md or the person sets another; changing this line changes it. A section under the retired Change Control heading, written by an earlier release, is still read. -->

## Deployment

- We hold deployment while we decide how to promote releases through the environments.
- The PRD calls for development, staging, and production to use the same container image, with environment configuration and a secrets manager.

## Code Style

- We follow idiomatic C# and use repository settings and .NET analyzers to check style in CI.
## Forbidden

<!-- Team-specific forbidden patterns -->

## Mandated

<!-- Team-specific mandates -->

## Corrections

<!-- Self-learning loop appends here. -->
