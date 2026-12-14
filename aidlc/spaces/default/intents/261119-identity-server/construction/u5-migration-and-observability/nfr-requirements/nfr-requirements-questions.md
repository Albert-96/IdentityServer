# U5 NFR requirements questions

## Q1. Production telemetry retention

The requirements call for separate retention and access controls for request logs, audit events and diagnostics. No approved durations are recorded. Should U5 require explicit per-stream retention settings from the operator before production, or ship with production defaults? If defaults are preferred, provide the durations for each stream.

[Answer]: Require operators to configure production retention separately for request logs, audit events, and diagnostics before production use.
