# Reliability requirements

- **NFR3.3** Preserve the inherited 99.9% availability, five-minute disaster RPO and one-hour RTO goals. Show that process interruption, SQL failure and transient collector failure surface resumable or recovery-required outcomes.
- **NFR3.4** Persist migration identity against the exact target, manifest digest and verified history. Test initial journal bootstrap, restart after schema commit before journal completion, invalid target or digest, concurrent attempts and unavailable recovery evidence.
- **NFR4.1** Hold authoritative tenant admission through each prune batch commit. Test catalog loss, stale admission, tenant move and two replicas competing for one job. Test that pruning cannot remove an unexpired token through an authorization cascade.
- **NFR9.1** Use a separate migration executable with the shared host release. The operator creates the backup under the SOP. Rehearse operator backup and restore, version parity and rollback on isolated catalog, pooled and dedicated stores.
