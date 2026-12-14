# Performance design

- **NFR2.1** Run paired baseline and background-work trials at the approved load. Report successful sign-in and token p95 independently alongside error and timeout rates. Preserve the 500 ms sign-in and 150 ms token targets.
- **NFR2.2** Limit batch size and worker concurrency, apply database command deadlines and monitor lock waits, schema upgrade time and oldest pending audit event. Keep maintenance-window evidence per target.

[Performance requirements](../nfr-requirements/performance-requirements.md)
