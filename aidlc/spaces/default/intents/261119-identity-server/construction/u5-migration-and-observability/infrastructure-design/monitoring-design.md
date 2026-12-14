# U5 monitoring design

| Signal | Verification |
|---|---|
| Audit SQL plus OTLP unavailable | Administrative change remains available, spool rejection is explicit, and standalone health or host logging raises a safe incident. |
| Partial/uncertain delivery | Pending operator case keeps batch member IDs and result counts. An authorized resolution records disposition before removing payloads or reclaiming space. |
| Retention and access | Compare each approved setting with effective storage retention. Validate that Tier 1 clearance applies even when searching by trace ID. |
| Prune and schema operations | Capture run ID, safe target classification, duration and outcome. Alert on missing completion, failures and blocked recovery. |
| Issuer | Separate application readiness, liveness and degraded telemetry. Verify key expiry and auth error alerts and measure latency independently of delivery retries. |

[Observability design](../nfr-design/observability-design.md)
