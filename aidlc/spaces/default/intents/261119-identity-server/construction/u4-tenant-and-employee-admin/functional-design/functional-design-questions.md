# U4 Functional Design questions

## Q1. Initial platform super admin identity binding

FR29 requires three named platform super admins in the product-company tenant. Subsequent root provisioning uses restricted maintenance outside the portal. The requirements do not specify how initial setup binds each root grant to a person.

Should the restricted bootstrap bind each grant to an existing, verified product-company account, or create three pending invitations and activate each grant only after that employee accepts and passes sign-in and MFA?

[Answer]: Bind the three initial grants to existing verified product-company accounts.
