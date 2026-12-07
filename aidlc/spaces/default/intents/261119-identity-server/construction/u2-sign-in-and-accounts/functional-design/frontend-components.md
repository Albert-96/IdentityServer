# U2 Account Experience

| Screen or region | Inputs and visible states | Interactions and server checks |
| --- | --- | --- |
| Invite activation | Trusted organization name, available sign-in paths, pending, completed, expired and unavailable states | Offer local setup when applicable and organizational SSO for a configured provider. Keep invite context on the server. On a failed provider return offer retry while the invitation is valid. |
| Local sign-in and MFA | Tenant display name, eligible authentication methods, pending challenge and neutral failure | Keep the account field on safe retries and clear secrets. Offer enrolled methods without exposing account details before primary proof. Check challenge expiry and assurance on the server. |
| Sign-in with a passkey | Ready, verifying, cancelled and unavailable states | Start a fresh challenge from an explicit action. Return to the available authentication methods when the user cancels. |
| Account and recovery | Profile, password recovery, pending email change and enrolled factor list | Use separate confirmation messages for both email addresses. Show recovery codes once upon generation. For external credential recovery, send the user to their organization's help path. |
| Consent | Tenant, client, requested scopes and approval or denial outcomes | Show the scope descriptions permitted for that registered client. The server rechecks the exact authorization transaction on submission. |
| Grants and sessions | Loading, empty, active, pending revocation, revoked and recoverable failure | Confirm which item will end before sending the request. Reconcile a lost response against current server state and display success only when the state is committed. |

Use keyboard-operable controls, descriptive labels, visible focus and announced status messages. After validation failure, move focus to the error summary and link its entries to the relevant fields. Preserve safe input across recoverable transitions. Clear password, code and credential material. Neutral recovery responses avoid revealing whether an account exists. Submit through the same tenant-scoped server checks as the corresponding use case.

Check first-time SSO activation and direct activation with keyboard and screen-reader navigation, including provider cancellation, expired invitation, and resuming an unfinished sign-in. Verify failure, pending and retry states without relying on color.

[Approved mockups](../../../inception/refined-mockups/mockups.md) and [U2 workflows](functional-spec.md)
