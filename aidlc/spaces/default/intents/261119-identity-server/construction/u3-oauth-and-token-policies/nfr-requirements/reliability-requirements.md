# Reliability requirements

- **NFR3.3** Target 99.9% monthly availability with two or more stateless replicas spanning zones. Exercise loss of a replica or zone, with RPO at most five minutes and RTO at most one hour.
- **NFR4.1** Verify cross-replica session reads using shared Data Protection keys and Redis. Demonstrate restart and failover preserve committed device approval and authorization state and do not permit duplicate grant consumption.
- **NFR4.2** Publish signing keys before activation and retain previous public keys through expiry of the last affected token. Exercise scheduled and emergency rollover. Use the inception proposal of 90-day rotation and an alert 30 days before expiry as the validation baseline.
- **NFR9.1** Verify one environment-configured image and separate backup-aware migrations on catalog, pooled and active dedicated stores. Exercise rollback and recovery and document operating procedures. Release promotion remains subject to the project release gate.
