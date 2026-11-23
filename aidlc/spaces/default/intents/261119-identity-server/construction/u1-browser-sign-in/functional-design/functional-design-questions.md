# Browser Sign-in Design Decisions

The approved first slice, mockups, and contracts settle the functional choices for U1. The tenant, user and verification clients use guarded development and test fixtures. The minimum registration form remains authorized and tenant-scoped. The product sign-in uses the approved UI design system. Production host configuration and performance verification are addressed by the corresponding infrastructure and release work.

## Q1. Which browser and API paths must U1 prove?

A. Exercise an authorized registration, the real local browser sign-in flow, and a signed API request for the expected tenant. Verify that a request under a different tenant is denied.
B. Verify each integration only with test doubles.
X. Other (please specify)

[Answer]: A. Already settled by US1.1 through US1.3 and the approved Bolt 1 delivery plan.

## Q2. What are the tenant discovery and credential boundaries?

A. Use valid hint, unique domain and organization code in the approved order. Bind the request to the selected tenant and check local membership.
B. Use a tenant selected entirely from an externally provided route.
X. Other (please specify)

[Answer]: A. Already settled by FR2, FR5 and the approved sign-in mockups.
