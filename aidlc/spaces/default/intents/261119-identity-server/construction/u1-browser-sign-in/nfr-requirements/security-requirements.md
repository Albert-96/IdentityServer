# Browser Sign-in Security and Privacy Requirements

| ID | Requirement | Verification |
|---|---|---|
| NFR1.1 | Enforce HTTPS and deployment-appropriate HSTS, Secure and HttpOnly auth cookies with an appropriate SameSite setting, explicit tenant and resource authorization, and approved login and token rate limits. | Negative tests reject untrusted traffic, wrong-tenant resource lookup, unauthorized admin writes, and repeated requests beyond the configured limits. |
| NFR1.2 | Protect issuer-hosted credential, organization-change, consent, and admin registration submissions with server-side CSRF validation bound to the flow or session. Commit the authorization request to the validated tenant, user and session before issuing a code. Redemption checks the stored bindings, exact registered redirect, S256 PKCE and one-use state. | Reject absent, expired, mismatched or cross-session CSRF values and replays. Show no token issuance when a code is used under a different tenant, client, session binding or verifier. |
| NFR1.3 | Use the tenant's explicit first-party exemption policy for the seeded browser client. A first-party flag alone grants no exemption. Keep client and signing secrets in protected configuration or vault-backed material. | Compare an exempt tenant with one where an identically named client still requires consent. Verify the approved secret never appears in logs or plaintext-at-rest records and only approved key material is published. |
| NFR6.1 | Minimize persisted authorization metadata and scope export and erasure by exact tenant and subject. Apply the approved retention rules and redact rejected or exported sensitive inputs. | Verify representative export and erasure fixtures with matching identifiers in another tenant, and inspect payloads for prohibited fields. |
| NFR6.2 | Target deployment and database routes only from the configured tenant catalog and preserve any configured regional route restrictions. | Confirm operations stay in the selected tenant's route. U6 verifies production data placement and retention with deployment evidence. |

Use OWASP ASVS Level 2 as the launch target and record independent security testing before release. Full account password policy and lockout behaviour mature in U2. Enforce the approved baseline protection on every U1 login path. Align the design with the approved OAuth BCP. [OAuth Security BCP](https://www.rfc-editor.org/rfc/rfc9700.html)

## Sources

- [Inception requirements](../../../inception/requirements-analysis/requirements.md)
- [U1 functional specification](../functional-design/functional-spec.md)
- [U1 business rules](../functional-design/rules.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
