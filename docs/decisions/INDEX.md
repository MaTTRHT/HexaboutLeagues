# ADR Index
Navigation index, not a substitute for reading an ADR.

| ADR | Decision | Status | Load when |
|---|---|---|---|
| [ADR-0001](ADR-0001-server-authoritative-results.md) | Server-authoritative league state and result validation | Proposed | match validation, points, rewards |
| [ADR-0002](ADR-0002-idempotent-match-reporting.md) | Idempotent match reporting | Proposed | API, reporting |
| [ADR-0003](ADR-0003-durable-client-report-queue.md) | Durable client report queue | Proposed | client persistence, retry, logout |
| [ADR-0004](ADR-0004-compatibility-and-feature-flags.md) | Old-client compatibility and feature flags | Proposed | API changes, rollout |
| [ADR-0005](ADR-0005-weekly-reset-settlement-rewards.md) | Weekly reset and settlement | Proposed | week boundaries, rewards job |

Rules: Accepted are current; Proposed need review; Rejected and Superseded are history; load only relevant ones; also check code and tests. To add: use ADR-TEMPLATE.md, next number, update this index. Never rewrite an accepted ADR; supersede it.
