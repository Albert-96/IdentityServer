# Performance requirements

- **NFR2.1** Measure client-observed token endpoint p95 below 150 ms at both approved rates, 100 requests/s initially and 1,000 requests/s at the design horizon. Use 30% authorization code, 45% refresh, 15% client credentials and 10% combined device and token exchange. Split the last bucket evenly for the baseline and report each grant separately.
- **NFR2.2** Run sustained, open-loop tests after warm-up across at least two replicas. Include DPoP and each enabled token format, exercise representative tenant and storage placement, and report throughput, p95 by grant, error counts, throttling, database waits and CPU. Measure successful issuance separately so fast rejections cannot mask regression.
- **NFR2.3** Preserve interactive sign-in p95 below 500 ms excluding external provider delay. Run sign-in alongside token workloads to measure contention.
