# Practices Discovery Questions

## Q1. How should changes merge into the project?

A. Use short-lived branches and squash-merge into `main` (Suggested).
B. Use a separate integration branch before merging into `main`. Specify the branch.
X. Other (please specify)

[Answer]: A

## Q2. Build a thin end-to-end slice first? A walking skeleton is a minimal version that runs the whole way through, built first to prove the pieces connect before the real features go in.

A. Yes, build and verify a thin slice first.
B. No, follow the Classic plan’s default and build in normal dependency order (Suggested).
X. Other (please specify)

[Answer]: A. Break the PRD into thin slices and work through them.

## Q3. When should tests be written?

A. Implement each testable layer, then write and run its tests (Suggested).
B. Write failing tests before implementation and then make them pass.
X. Other (please specify)

[Answer]: A

## Q4. How should releases move through environments?

A. Deploy automatically to staging on merge and require manual approval for production (Suggested).
B. Require manual approval for staging and production.
X. Other (please specify)

[Answer]: X. Hold deployment. The team has not decided on deployment practices.

## Q5. How should the team enforce C# code style?

A. Follow idiomatic C# and use repository settings and .NET analyzers to check style in CI (Suggested).
B. Follow idiomatic C# and check style during code review.
X. Other (please specify)

[Answer]: A. Use .NET analyzers.
