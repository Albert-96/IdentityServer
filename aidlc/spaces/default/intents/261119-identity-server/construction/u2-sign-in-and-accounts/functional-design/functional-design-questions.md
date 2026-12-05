# U2 Functional Design Questions

## Q1. [Product] First-time sign-in with an external identity provider

Should an invited user be able to activate their account through the configured identity provider, or should they set up a local account first? The approved requirements specify invite-only onboarding and just-in-time provisioning through external sign-in. They leave the order of those steps open.

A. Allow either local setup or external sign-in during invitation activation. Create the account only after validating the invitation and the external identity against the same tenant and invitee.
B. Require local account setup during invitation activation. Let the user link their external identity after signing in to that account.
X. Other (please specify)

[Answer]:

Sources: [Approved requirements, FR9 and FR10](../../../inception/requirements-analysis/requirements.md#authentication-and-accounts), [Approved stories, US2.4 and US3.1](../../../inception/user-stories/stories.md), and [Federation contract, C06](../../../inception/contract-design/contract-summary.md#c06--federation-and-messaging-adapters).
