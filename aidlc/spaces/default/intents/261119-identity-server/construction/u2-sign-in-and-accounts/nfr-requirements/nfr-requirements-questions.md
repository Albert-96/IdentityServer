# U2 Non-Functional Requirements Questions

## Q1. [Data protection] Retention for account exports and erasure receipts

Is there an approved retention period for the generated account-export file and the receipt showing that erasure completed? U2 needs both time limits to verify automatic expiry and removal. The account-data contract already requires an approved policy for export and erasure.

A. Use the approved policy now. Provide the retention period for generated exports and for erasure receipts, or identify the policy that gives both.
B. Make the retention periods deployment settings. Verify expiry using test values and require approved settings before enabling the privacy workflow in production.
X. Other (please specify)

[Answer]: B. Make both retention periods configurable per deployment. Use test values to verify expiry and removal. Require approved values before enabling the privacy workflow in production.

**Mode:** chat
**Recorded at:** 2026-12-05T10:29:56Z

[Privacy requirement](../../../inception/requirements-analysis/requirements.md#non-functional-requirements) and [account-data contract](../../../inception/contract-design/contract-summary.md#c09--personal-data-requests-and-authorization-storage)
