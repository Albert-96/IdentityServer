# Domain Design Questions

The [approved requirements](../requirements-analysis/requirements.md) and [stories](../user-stories/stories.md) define the first browser sign-in slice and the employee and tenant administration boundaries.

## Q1. How should employee and tenant administration share business logic?

A. Give the employee portal and tenant portal/API separate entry points and permission policies. Share tenant-level user and client operations behind them so both apply the same business rules (Suggested).
B. Give employee and tenant administration separate implementations of those operations.
X. Other (please specify)

[Answer]: Use a shared permission vocabulary and distinct role grants. Platform admins and tenant admins can both receive Tenant.CreateUsers, with tenant admins scoped to their own tenant and platform admins using the employee portal. Only platform admins receive Tenant.Profile.Edit of those two roles. Share the underlying user-creation rules.

## Q2. Who should own tenant routing?

A. Have one tenant component own the tenant directory, discovery, and storage routing. Sign-in and administration use its resolved tenant context (Suggested).
B. Keep tenant directory ownership in one component, with a separate discovery component for sign-in.
X. Other (please specify)

[Answer]: A. Yea we could keep both steps in one tenant component.
