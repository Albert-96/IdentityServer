# Scalability design

- **NFR3.1** Reuse the shared host and trust catalog routing at each replica. Exercise a large and several small tenants with both storage tiers and separate connection pools where the placement differs.
- **NFR3.2** Run the copy in bounded tenant-scoped batches. Limit concurrent moves using measured source and destination headroom. Measure database waits and resource pressure for unrelated tenants while copying.

[Scalability requirements](../nfr-requirements/scalability-requirements.md)
