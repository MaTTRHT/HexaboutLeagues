# ADR-0005: Weekly reset and settlement
- Status: Proposed
- Date: 2026-12-22
- Decision owner: Engineering
- Related ADRs: ADR-0001, ADR-0002
- Related documents: PRD.md, DESIGN.md §1/§6, docs/contracts/api-contract.md

## Context
Weekly leagues of 50; top 10 win coins and promote, bottom 10 relegate (D6). The PO said "resets at midnight" without a time zone; multiple servers are possible later; players can be offline at reset; coins are real money and payouts must be exactly-once and auditable.

## Decision Drivers
Correctness of money movement, one-person operability, worst-network players, future multi-server option.

## Considered Alternatives
### A. Per-player time-zone reset
Fair locally; a league spans ~49 week boundaries; settlement nightmare. Rejected.
### B. Per-region reset
Regions aren't a product concept; N jobs. Rejected for now.
### C. One fixed boundary per server (chosen)
Monday 00:00 UTC on the current server; a future server sets its own single boundary (D4).
### Payout: direct wallet call vs outbox (chosen: outbox)
Direct calls risk double-pay/lost-pay on crash. Outbox rows + worker with stable reference `(settlementId, playerId)` — the wallet adds coins only once per reference — make retries exactly-once and auditable (D3).
### Grace: 24 h vs lock window (chosen: lock window)
24 h grace would leave the new week half-started; the user chose a **3 h lock**: battles lock at reset, the client stops sending at T+2.5 h, the server finalizes in the last 30 min, anything later is ignored (D5). Server time only; phone clocks never trusted.

## Decision
Reset = Monday 00:00 UTC (per server). Inside the 3 h lock window the worker: (1) pre-assigns active players (last 2 weeks) to groups of 50 within their tier, jittered (D8); (2) settles previous week from confirmed results — top 10 promoted + coins via rank-spread remote-config tables (D6/D7), bottom 10 relegated (relegation only from groups > 25); (3) drains payout outbox; (4) computes previous-week global result per player ("#203 / top 5%"), static all week (D9). Client cutoff T+2.5 h; late reports → `rejected-late` (permanent).

## Rationale
One boundary keeps settlement a single deterministic job; the outbox converts crash-unsafe "at-least-once" payouts into exactly-once; the lock window gives a bounded, testable finalize phase and removes the provisional-points carry-over problem.

## Consequences
### Positive
- Money can't double-pay or vanish; settlement resumable; reset moment identical for all players of a server.
### Negative
- A match ending 2.6 h after reset never counts (accepted, documented limitation); 3 h dead period at week start.
### Risks
- Settlement overrun — mitigated by resumable job + P1 alert at 30 min stall (OPS.md); wallet outage — outbox retries with same reference.

## Implementation Implications
Tables LeagueSettlement, WalletOutbox, CoinLedger (unique `(settlement_id, player_id)`); worker jobs (assign, settle, payout, last-week compute); config tunables (`lockHours`, `clientCutoffHours`); backend stub tests + settlement idempotency tests.

## Validation
Backend tests: dedup, lost-response; settlement idempotency tests; manual: forced restart mid-settlement resumes without double payouts.

## Revisit Conditions
Second server/region; player research showing reset-hour churn; wallet reference semantics weaker than documented.
