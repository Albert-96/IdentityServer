# Identity Server Refined Mockups

## Browser sign-in · first slice

An application starts sign-in and returns the user to its registered callback on success. The identity server displays neutral styling. A valid app hint can take the user directly to the credential form. Organization branding is a later feature.

```text
+--------------------------------------+
| Sign in                              |
| Work email                           |
| [                                  ] |
| [ Continue ]                         |
| Use an organization code             |
+--------------------------------------+
```

If neither the hint nor the email domain identifies one organization, show an **Organization code** field and explain where the user can find it. Once resolved, display **Sign in to [organization name]**, then the appropriate local sign-in or federation action. For local sign-in, show email, password, **Sign in**, and **Forgot password?** when account recovery is available. Show a text error alongside invalid inputs. A failed credentials or membership check uses neutral copy and issues no session or tokens for that organization.

On phones, use one column and full-width primary actions. The first slice ends when the test web app returns from sign-in and the sample API accepts the expected tenant’s token and denies a mismatched tenant.

## Later sign-in and account screens

| Screen | Main content and action | Other states |
|---|---|---|
| Invitation | Confirm organization, verify invitation, finish account setup | Expired or used invitation, retry with a fresh invitation |
| MFA and recovery | Enter authenticator code, switch to a recovery code | Invalid or spent code, unavailable method, retry |
| Passkey and step-up | Use enrolled passkey or complete the requested stronger or fresher sign-in | Cancelled prompt, unsupported browser, available recovery path |
| Account | Profile, password, email verification, MFA methods | Pending verification, saved, validation error |
| Consent | Client name, organization, requested scopes, allow or deny | Tenant-specific first-party exemption, previously granted scopes |
| Grants and sessions | Separate lists with revoke actions and consequences explained | Empty, revoked, stale list, failed or partial refresh |
| Device sign-in | Enter displayed device code, confirm client and organization | Invalid or expired code, approved, denied |

Public self-registration is deferred for the invite-only first release.

## Employee portal · create a tenant

```text
+----------------------------------------------------+
| Tenants / Create tenant             Step 1 of 2    |
| Tenant details                                     |
| Organization name [                              ] |
| Organization code [                             ] |
| [ Cancel ]                              [ Next ]   |
+----------------------------------------------------+
```

```text
+----------------------------------------------------+
| Tenants / Create tenant             Step 2 of 2    |
| First tenant admin                                 |
| Tenant summary                          [ Edit ]   |
| Admin email [                                    ] |
| [ Back ]             [ Create tenant and admin ]   |
+----------------------------------------------------+
```

Show success with tenant details and first admin status. If provisioning is incomplete, show which part succeeded and give a safe retry for the remaining step. Platform admins can onboard and support any tenant through this portal. A distinct **Platform admins** area lets the platform super admin add, edit, and configure employee platform admins.

## Tenant administration

Desktop landing pages use a tenant heading, section navigation, search and filters, and a results table. On narrow screens, collapse navigation and show row summaries with detail links. Use accessible tables when relationships among columns matter.

- **Tenant admin:** users and invitations, client registrations, API scopes, identity providers, and consents for the current tenant. The Clients section includes sign-in redirect URIs, post-logout redirect URIs, grants, and scopes.
- **Read-only support:** authorized detail views without mutation actions.

## First-slice registration and credentials

**Test client registration · authorized admin**

```text
Clients / Register client               Tenant: Acme
Client name       [Test web app]
Client type       [Confidential]
Callback URL      [https://app.example.test/signin-oidc]
Allowed grant     [Authorization Code with PKCE]
Allowed scopes    [openid] [sample-api]
[Cancel]                                      [Register]
```

Show a field error for an invalid or duplicate callback. After registration, show the client ID and saved configuration. Reject an unauthorized request without changing the tenant's registrations.

```text
Desktop                                  Phone
Sign in to Acme                          Sign in to Acme
Email    [                        ]      Email
Password [                        ]      [                    ]
[Sign in]    [Use another org]           Password
                                         [                    ]
                                         [      Sign in      ]
                                         Use another org
```

Place missing-field errors below the relevant input. On a denied sign-in, show “We couldn't sign you in with those details” above the form and return focus to the error summary. Keep the email available for correction and clear the password. Use the same denial copy for invalid credentials and missing tenant membership.

## Portal list and detail views

| Role and screen | Visible actions | Result or denied state |
|---|---|---|
| Platform admin · Tenants | Search tenants, open a tenant, and select Manage tenant to enter support mode. Create tenant starts the two-step form. | Show the selected tenant and the employee’s platform identity. Users supports invitations and authorized tenant-admin changes. |
| Platform super admin · Platform admins | Search employees, Add platform admin, or open an existing account and Edit. | Show the saved account and current access. Requests by ordinary platform admins receive Access denied. |
| Tenant admin · Organization workspace | Open Users, Clients, Scopes, Identity providers or Consents. Open a row to view details and use the appropriate create, edit, invite or revoke action. | Show saved changes in the current tenant. A direct link to another tenant returns Access denied. |
| Tenant admin · Organization workspace / Clients | List registrations, open details, and edit sign-in redirect URIs, post-logout redirect URIs, allowed grants, and scopes when authorized. | Save valid changes within the current tenant. Show field-level errors for invalid input. Return Access denied for another tenant or a missing operation permission. |
| Read-only support · Record details | Search and open permitted records. Show a Read-only status and detail fields. | Mutation actions are absent from the view. Direct attempts receive Access denied. |

```text
Acme / Users             [Search users]   [Invite user]
Name                     Email            Status
Lee Rao                  lee@example.test Invited [View]

Acme / Users / Lee Rao                   Status: Invited
Invitation delivery: Pending              [Back to users]
```

Use the same list/detail structure for **Platform admins** and tenant resources, with role-specific actions in the page header. On narrow screens, open detail pages separately. Access denied shows a short explanation and a link back to the last authorized list.

### Full client registration form

```text
Acme / Clients / Edit Expense App
Sign-in redirect URI     [https://app.example.test/signin-oidc       ]
Post-logout redirect URI [app.example.test/signed-out                ]
Enter an absolute post-logout redirect URI, including its scheme.
[Cancel]                                                     [Save]
```

Use separate labeled fields for sign-in and post-logout redirect URIs. On an invalid submission, show a text error next to each invalid field, retain the entered values for correction, and leave the saved registration intact.

## Invitation, consent, and access management screens

**Invitation activation**

```text
Join Acme
Invitation for lee@example.test
Password          [                       ]
Confirm password  [                       ]
[Back to app]                   [Activate account]
```

Success confirms activation and offers **Continue to sign-in**. An expired or used invitation shows a safe explanation and prompts the user to contact their tenant admin for a new invitation. Public self-registration stays deferred.

**Consent**

```text
Acme / Allow Expense App to access your account?
Requested access
- View your work email
- Read expense records
[Deny]                                      [Allow]
```

Allow returns to the registered client with the grant. Deny returns an authorization denial. A tenant-specific first-party exemption skips this screen only when that tenant's policy permits.

**Grants and sessions**

```text
Acme / Account access                 [Grants] [Sessions]
Grants:   Expense App / Work email               [Revoke]
Sessions: Web app / Last active today            [Revoke]
```

Show organization, client or session, and last activity or granted access where available. Confirm the specific item and explain that already-issued tokens validated offline can remain usable until expiry. **Cancel** returns focus to the row. On success, update the list and announce the change. If revocation fails, keep the row visible with an error and **Try again**. If a refresh fails after revocation succeeds, report that the list could not refresh and let the user reload it.

## Employee portal · tenant support

```text
Tenants / Acme                            [Manage tenant]

Managing Acme                       [Exit tenant support]
Signed in as: Employee / Platform Admin
[Users] [Tenant admins] [Clients]
Tenant admins                          [Add tenant admin]
```

While the portal requests support access, show progress and disable tenant actions. On denial, keep the tenant overview visible and show an error. When support access expires, explain that a new request is required, with **Request support access again** and **Return to tenants** actions. Preserve unsaved input where safe and require a fresh submit after access is restored. Switching tenants starts a separate support request.

## Sources

- [Approved stories](../user-stories/stories.md)
- [Approved requirements](../requirements-analysis/requirements.md)
- [Approved team practices](../practices-discovery/team-practices.md)
- [Mockup decisions](refined-mockups-questions.md)
- [Angular and PrimeNG v21 design system](design-system-mapping.md#frontend-implementation)
