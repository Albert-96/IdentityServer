# U5 NFR design questions

## Q1. Administrative changes when durable audit storage is unavailable

An unavailable collector can be handled by retrying events already saved in durable storage. If both the collector and the durable handoff are unavailable, U5 cannot preserve the audit evidence for a new sensitive administrative change.

Should the system temporarily refuse changes that require Tier 2 audit until it can save the record, or allow the change and raise an operational incident about the missing record?

[Answer]: Allow sensitive administrative changes when logging is unavailable. Retry audit events that were durably saved. Surface any inability to save an audit event as an operational incident.
