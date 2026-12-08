# U3 NFR requirements questions

## Q1. Peak token endpoint workload

NFR2 sets token endpoint p95 below 150 ms at expected peak. NFR3 sets 100,000 sign-ins/hour initially and a design target of 1 million sign-ins/hour. Sign-ins alone cannot quantify refreshes, service credentials, device polling or token exchanges.

Should U3 use a provisional benchmark of 100 token requests/second initially and 1,000 requests/second at the design horizon, with 30% authorization code, 45% refresh, 15% client credentials and 10% combined device and exchange traffic? Or is a different peak or traffic mix expected?

[Answer]: Use the proposed baseline of 100 requests/second initially and 1,000 requests/second at the design horizon, with 30% authorization code, 45% refresh, 15% client credentials and 10% combined device and exchange traffic.
