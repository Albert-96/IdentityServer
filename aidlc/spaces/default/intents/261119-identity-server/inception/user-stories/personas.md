# Identity Server Personas

## First-slice personas

- **End user.** Signs in from a browser or other client, wants to reach the correct organization and complete sign-in without confusing account or tenant prompts.
- **Application developer.** Integrates an app using standard libraries, wants a predictable registration and configuration path. An authorized admin registers the first test client.
- **API owner.** Protects APIs consuming the shared issuer’s tokens, wants predictable validation and tenant enforcement.

## Administration and assurance personas

- **Platform super admin.** Manages employee platform admin accounts through the internal portal.
- **Platform admin / platform operator.** An employee who uses the internal portal to onboard and support any tenant without an assignment. Handles tenant storage and operational responsibilities where authorized.
- **Tenant admin.** Manages users, client registrations, scopes, identity providers, and consent within one organization. Uses the portal or tenant-facing API to maintain client registrations, including redirect URIs, allowed grants, and scopes. Needs confidence that operations stay within the tenant boundary.
- **Read-only support.** Investigates issues within authorized visibility. Needs enough detail to help while leaving records intact.
- **Security staff.** Verifies authentication controls, revocation, audit evidence, and launch readiness. Needs actionable evidence without exposing personal information.
- **Compliance staff.** Oversees privacy requests, retention, and applicable residency obligations. Needs exports and erasure evidence with tightly scoped access.

Security and compliance staff share stories where they verify the same controls. Platform super admins, platform admins, tenant admins, and read-only support have separate permission checks.

## Sources

- [Approved requirements](../requirements-analysis/requirements.md)
- [Story planning decisions](user-stories-questions.md)
