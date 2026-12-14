# Reliability requirements

- **NFR3.3** Verify at-most-one authoritative write route, including with a stale cached route held by another replica. The move must drain admitted in-flight writes and fence the previous route before cutover, and block unsafe writes following an ambiguous failure.
- **NFR3.4** Exercise retries after each durable provisioning or move transition. Verify exactly one initial admin and one credentialless support identity, unchanged unrelated tenants, continuity of committed data, and a resumable operation outcome.
- **NFR3.5** Apply the project’s 99.9% monthly availability objective, five-minute RPO and one-hour RTO to service continuity. Measure and report planned tenant write pauses separately under each approved move window. Abort or follow the approved recovery plan when preflight assumptions fail.
- **NFR4.1** Test the same administrative session on two replicas and verify tenant route changes cannot admit old-route writes after cutover.
- **NFR9.1** Verify the shared image and separate migration job against catalog, pooled and active dedicated databases. Exercise move rollback and recovery with preserved backup evidence and record outcomes in the runbook.
