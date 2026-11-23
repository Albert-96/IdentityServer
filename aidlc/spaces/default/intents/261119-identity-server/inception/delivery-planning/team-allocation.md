# Identity Server Delivery Ownership

A Bolt is one build pass over a unit with a demo and verification. Plan a single AI developer role for each Bolt under the classic scope. The user approves what proceeds at the workflow checkpoints. Design and independent review follow the applicable stage assignments.

| Bolt | Unit | Planned builder |
|---|---|---|
| 1 | U1 · Browser sign-in | `aidlc-developer-agent` |
| 2 | U2 · Sign-in and account management | `aidlc-developer-agent` |
| 3 | U3 · OAuth clients and token policies | `aidlc-developer-agent` |
| 4 | U4 · Tenant and employee administration | `aidlc-developer-agent` |
| 5 | U5 · Migration and observability | `aidlc-developer-agent` |
| 6 | U6 · Packaging and release verification | `aidlc-developer-agent` |

Each unit completes its applicable design, code plan approval, implementation, and verification before the next unit begins. Use a short-lived branch per unit and squash-merge approved work to `main`. Notify the user at the first Code Generation plan approval before application coding begins.

The project will identify external owners for environment access, provider registrations, observability, and release promotion when those dependencies are needed. [External dependency map](external-dependency-map.md)
