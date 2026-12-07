# U3 Functional Design Questions

## Q1. [Product] Sender-constrained tokens in the first release

Which opt-in token binding should U3 ship first? The requirements name DPoP and mutual TLS (mTLS) as options and leave the initial choice open.

A. Ship DPoP first. It binds tokens to a client-held key and can cover browser and mobile clients. Defer mTLS.
B. Ship mTLS first for clients that can present a certificate, such as managed services. Defer DPoP.
C. Ship both and let each eligible client use its configured method.
X. Other (please specify)

[Answer]: A. Ship DPoP first and defer mutual TLS.

[Approved requirements](../../../inception/requirements-analysis/requirements.md#protocols-clients-and-tokens) · [DPoP](https://www.rfc-editor.org/info/rfc9449/) · [Mutual TLS](https://www.rfc-editor.org/info/rfc8705/)
