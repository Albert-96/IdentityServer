# U4 NFR design questions

## Q1. Sign-ins during a tenant move

New sign-ins and token refresh can write session and authorization records. During the approved write pause, the simplest safe design returns a temporary maintenance response for those operations for the tenant being moved. Keeping them available throughout would require additional replication or write-routing work. Other tenants continue normally.

Can the tenant being moved temporarily pause new sign-ins and token refresh during its approved window?

[Answer]: Pause all activity for the affected tenant during its agreed off-hours maintenance window. Other tenants remain available.
