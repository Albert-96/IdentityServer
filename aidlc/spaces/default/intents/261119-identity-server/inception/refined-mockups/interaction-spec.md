# Interaction Specification

## Sign-in and tenant selection

- **Sources:** FR2, FR5–FR9, FR15.1, US1.1–US1.3, US2.1–US2.4.
- **Inputs:** App tenant hint, work email, organization code when needed, and tenant-appropriate credentials or federation.
- **Behavior:** Try a valid app hint first, then unique email-domain resolution, then prompt for the organization code. Update the organization name only after resolution. Verify membership during sign-in. Preserve the authorization request when moving between discovery and credentials.
- **States:** Idle, checking, organization needed, organization unavailable, credentials required, MFA or federation required, redirecting, denied. Avoid account-existence disclosures. Return to the registered callback on success. Token and tenant checks belong to the sample API in the first slice.
- **Accessibility:** Use persistent labels, logical focus order and text errors. Focus the new heading after moving between forms. Announce progress without repeating every keystroke.

## Tenant provisioning form

- **Sources:** FR4, FR26, US5.1, US5.6.
- **Inputs:** Tenant details in step one and initial tenant admin details in step two. Show the step number, previous-step navigation and a reviewable summary.
- **Behavior:** Validate required and duplicate values, retain safe entries on Back, and prevent repeat submissions while a request is pending. Only an authorized employee platform admin can submit via the internal portal. The tenant-facing API cannot provision or modify global tenant lifecycle state.
- **States:** Empty, invalid, ready, submitting, complete, failed and partially complete. If tenant creation succeeded but first admin creation did not, display the existing tenant and resume only the unfinished action. Create a separate tenant admin invitation status if delivery is asynchronous.
- **Accessibility:** Link validation messages to inputs and focus the summary after an invalid submit. Use an announced status message for pending and completed outcomes.

## Tenant admin and account actions

- **Sources:** FR10–FR14, FR17, FR19, FR23–FR24, FR26–FR28, US3.1–US3.5 and US5.2–US5.5.
- **Components:** Resource list, detail view, create and edit forms, invite action, revocation confirmation, activity status. Preserve filters when returning from details. For empty collections, explain the next available action for the current role.
- **Behavior:** Verify the role, operation permission, and target tenant and resource access for each action. Tenant admins manage their tenant’s users, client registrations, scopes, identity providers, and consents. Authorized tenant admins can manage any registration in their tenant through the portal or tenant-facing API. Deny cross-tenant actions and actions outside the caller’s permissions. Read-only support can inspect authorized records. Platform admin account management belongs to the internal employee portal.
- **Client registration validation:** Capture sign-in and post-logout redirect URIs in separately labeled fields in the full create and edit forms. Validate each URI against the applicable registration policy and store each accepted value for exact matching in its respective flow. On invalid input, block the save, keep entered values, and show a specific text error next to each invalid field or URI entry. Link the error summary to the affected fields and focus it after submission. Leave the saved registration intact until a valid submission succeeds.
- **Audit:** The product emits Tier 2 events through OpenTelemetry. Authorized viewing, search and export occur in the observability platform. No product screen or management API exposes logs or support-request history.
- **Revoke:** Explain the difference between stopping refresh or ending a central session and an offline-validated JWT remaining usable until expiry. The service sends no push logout notification. Update the relevant list and display success or actionable failure.
- **States:** Loading, empty, stale, forbidden, validation error, partial load, retry, saved and revoked. Preserve completed actions when retrying and announce any changed row status.

## Employee tenant support

- **Sources:** FR29–FR30, US5.6–US5.7.
- **Entry:** From an existing tenant detail page, an employee platform admin selects Manage tenant. The portal backend requests support access through token exchange and keeps the token server-side. The employee stays signed in and the current target tenant is visible.
- **States:** Pending, active, denied and expired. A new authorized request is required after the ten-minute expiry or when changing tenant. Failed requests leave tenant operations disabled.
- **Actions:** Show the allowed tenant operations, including adding or editing tenant admins. Exit returns to the tenant overview and clears the portal's active support context. It does not revoke the issued access token.

## Tenant management API developer experience

- **Sources:** FR16–FR19, FR25–FR26, US4.5–US4.6 and US5.2–US5.3.
- Provide API documentation for tenant context, scopes, authorized resources, CRUD examples, and stable error responses. Show a tenant admin managing client registrations with the `tenant-admin` scope and the required tenant and operation permissions. Include examples of authorization failures, invalid and conflicting input, and safe retries where supported. Keep global lifecycle actions in the internal employee portal.
- Document the first browser integration separately with discovery, exact callback registration, Authorization Code with PKCE, and sample API token validation.

## Responsive behavior

Use a single-column sign-in and account flow on narrow screens. Switch admin split panes to list and detail navigation when space is limited. Preserve access to primary actions, validation, keyboard focus and readable table content at narrow widths.

## Sources

- [Approved stories](../user-stories/stories.md)
- [Approved requirements](../requirements-analysis/requirements.md)
- [Mockup decisions](refined-mockups-questions.md)
