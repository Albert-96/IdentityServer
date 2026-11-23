# Design System Mapping

Use a neutral base for the initial sign-in experience. The organization name is context shown after discovery. Branding customization can be added later.

## Frontend implementation

Render the Identity Server product UI in Angular, including sign-in, self-service account screens, and both administration portals. Use PrimeNG v21 components or their documented directives for all UI controls. Use semantic HTML for structure, headings, landmarks, and accessible labels. Implement buttons, fields, selects, tables, dialogs, and feedback through PrimeNG v21.

This UI decision applies to the Identity Server application delivered for self-hosted and cloud deployments. Source is user decision 79ab8f73.

| Pattern | Component and variants | Use |
|---|---|---|
| Screen shell | Single-column auth shell, admin shell with navigation | Sign-in and account versus admin workspace |
| Input | Labeled text, email, password, search, select | Tenant discovery, credentials, provisioning and admin CRUD |
| Action | Primary submit, secondary Back, quiet links, destructive confirm | Sign-in, form navigation, delete and revoke |
| Step indicator | Numbered two-step indicator with current step text | Create tenant and first admin |
| Feedback | Inline error, summary, status banner, progress indicator | Validation, loading, partial success, retry |
| Collection | Table with header cells, narrow summary list, empty state | Tenant and admin lists, grants and sessions |
| Confirmation | Focus-managed dialog with explicit action and consequence | Revoke and irreversible mutations |

Use readable typography, visible focus, sufficient contrast, and status labels alongside color. Keep admin design desktop-first and switch to readable list or detail patterns at narrow widths. Choose breakpoints when content needs them. Verify the assembled screens against the accessibility checklist.

## Sources

- [Approved requirements](../requirements-analysis/requirements.md)
- [Mockup decisions](refined-mockups-questions.md)
- [PrimeNG v21 documentation](https://v21.primeng.org/)
