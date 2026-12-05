# Browser Sign-in Reliability Requirements

| ID | Requirement | Verification |
|---|---|---|
| NFR3.3 | Support a 99.9% monthly availability target and recovery targets of RPO at most five minutes and RTO at most one hour. | Define a successful service request SLI with explicit exclusions for expected invalid user requests. U6 rehearses replica loss and data restore with timestamps and measured recovery. |
| NFR4.1 | Existing sessions survive movement to another replica. Share persistent Data Protection keys and Redis-backed session state within one deployment and isolate each environment. | Sign in on one test replica, switch to another, and validate the unexpired session. Exercise missing session state and dependency outages as safe failures. |
| NFR4.2 | Publish a new issuer public key before issuing with it and keep the retiring public key available through the expiry of the last affected token. | U1 verifies discovery and active issuer key publication. U3 extends rotation behavior and U6 verifies old and new tokens through the complete overlap. |
| NFR9.1 | One versioned application image works across development, staging and production with environment configuration and vault secrets. Schema upgrades use the separate migration executable. | Exercise the image with separate configuration and non-production secrets. U5 and U6 verify migration backups, rollback and version parity. |

Do not treat deployment as approved. The release promotion decision remains outstanding.

## Sources

- [Inception requirements](../../../inception/requirements-analysis/requirements.md)
- [U1 functional specification](../functional-design/functional-spec.md)
- [U1 business rules](../functional-design/rules.md)
- [Shared contracts](../../../inception/contract-design/contract-summary.md)
