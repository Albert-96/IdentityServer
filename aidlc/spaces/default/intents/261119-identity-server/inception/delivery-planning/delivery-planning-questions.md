# Delivery Planning Questions

Start with the approved browser sign-in slice. It demonstrates client registration, sign-in with Authorization Code and PKCE, and the sample API accepting the expected tenant and denying a mismatch. Build the Identity Server screens for this slice in Angular using PrimeNG v21 controls. See the [unit plan](../units-generation/unit-of-work.md) and [design system](../refined-mockups/design-system-mapping.md#frontend-implementation).

Construction is currently set to complete one unit at a time with verification at each checkpoint. Deployment remains on hold while the team decides how to promote releases. The project does not yet have an application verification command to approve.

## Q1. What scope should the first production release target?

A. Target the approved Must Have stories and launch checks. Deliver them in increments after the browser sign-in slice. Keep public self-registration, early revocation of delegated support tokens, and detailed OTLP per-event reconciliation deferred as already agreed (Suggested).
B. Set a smaller v1 target. Prioritize browser and service clients, invitation-based onboarding, tenant administration, and the required security, audit, and operational checks for the shipped flows. Document which remaining client profiles and capabilities follow later.
X. Other (please specify)

[Answer]: A. Target the approved Must Have scope and launch checks for v1, with the existing deferrals for public self-registration, early revocation of delegated support tokens, and detailed OTLP recovery.

**Recorded:** 2026-11-22T04:08:11Z. **Mode:** chat. **Source:** message ddbcba5b.

## Q2. After the browser check, which work should take priority?

A. Prioritize sign-in and account management so invitations, recovery, and stronger sign-in can be verified before broadening the supported client flows (Suggested).
B. Prioritize protocol and token capabilities so more application types can integrate earlier. The two units depend on the same browser sign-in foundation. Their dependency graph does not impose an order between them.
X. Other (please specify)

[Answer]: A. Prioritize sign-in and account management after the first browser sign-in slice.

**Recorded:** 2026-11-22T04:08:11Z. **Mode:** chat. **Source:** message ddbcba5b.

## Q3. How should we group work for review?

A. Plan one Bolt, a build pass ending in something that runs, per approved unit, with its own demo and verification. Use the current serial implementation and checkpoint settings (Suggested).
B. Plan a shared demo and delivery milestone for related units after the first browser slice, while preserving the individual unit checkpoints.
X. Other (please specify)

[Answer]: A. Plan one Bolt per unit with its own demo and verification. Keep serial, unit-by-unit Construction with individual checkpoints.

**Recorded:** 2026-11-22T04:08:11Z. **Mode:** chat. **Source:** message ddbcba5b.

External provider registrations, the production observability platform, and release promotion approval can be planned as separate dependencies. Use local fixtures for the browser slice and for provider contracts where practical. Bring any fixed release dates, named external owners, or known lead times into the delivery plan.

## Before application coding

The user asked to be informed before coding starts. Notify them when the first Code Generation plan is ready and wait at its approval gate before applying application code changes. Source is message ddbcba5b.
