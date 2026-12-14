# Schema operations and audit delivery

## Schema upgrade

The operator creates the target backup under the operational SOP. Keep the backup and restore evidence with the release. The migration executable validates the target and manifest before applying schema changes.

Supply `IDENTITYSERVER_MIGRATION_CONNECTION` through the job's secret configuration. Point it to an explicit existing database and use the dedicated migration identity. Supply `IDENTITYSERVER_RELEASE_HOST_VERSION` from the corresponding release.

The versioned JSON manifest has these keys.

| Key | Value |
|---|---|
| `context` | `catalog` or `tenant` |
| `dataSource`, `database` | Expected SQL data source and database |
| `hostVersion` | Compatible host release version |
| `artifactSha256` | SHA-256 of the release's `IdentityServer.Infrastructure.dll` |
| `predecessor` | Expected predecessor migration ID, or null for an empty schema |
| `migrations` | Ordered consecutive EF migration IDs beginning after the predecessor |

Run `IdentityServer.Migrations <manifest.json> <run-guid>` separately for the catalog, pooled store and each active dedicated store. Use the same run ID, target, host package and manifest bytes when resuming. The executable creates its per-database journal while holding the maintenance lock. Native migration history is authoritative. Investigate incompatible versions and recovery-required outcomes before using the SOP to resume or restore.

## Audit and telemetry

Configure production request-access, audit and diagnostic retention with `IdentityServer:TelemetryRetention:RequestAccessDays`, `AuditDays` and `DiagnosticsDays`. Confirm the effective settings, protected access and accepted-record immutability in receiving storage before promotion.

Configure `IdentityServer:AuditDelivery` with the authenticated collector URL, token, audit database connection, payload capacity and an independently monitored local incident directory. Apply the catalog schema to the dedicated audit database before enabling it. Parallel configuration under `IdentityServer:Telemetry` supplies the logs, metrics and traces endpoints and secret-backed OTLP headers. Keep the incident directory writable only by the service identity and approved operators, with durable storage across restarts.

Use `/health/telemetry` and the separate host operational monitoring path to detect spool outages. A saved event retains its original producer ID. A partial or uncertain delivery stays in the spool with its batch ID and result evidence. Review the receiver's evidence before closing the batch. Run `IdentityServer.Migrations --reconcile-audit <batch-guid> <stored|lost|closed>` using `IDENTITYSERVER_AUDIT_OPERATOR_CONNECTION` and the explicit `identityserver_audit_operator` SQL database role. Restrict acknowledgement to that identity and retain the recorded disposition. Keep independent incident evidence until operations acknowledges it.
