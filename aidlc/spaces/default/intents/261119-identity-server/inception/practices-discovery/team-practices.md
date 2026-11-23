# Team Practices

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

## Deployment

- We hold deployment while we decide how to promote releases through the environments.
- The PRD calls for development, staging, and production to use the same container image, with environment configuration and a secrets manager.

## Code Style

- We follow idiomatic C# and use repository settings and .NET analyzers to check style in CI.
