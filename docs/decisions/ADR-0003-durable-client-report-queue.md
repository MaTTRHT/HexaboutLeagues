# ADR-0003: Durable client report queue
- Status: Proposed
- Date: 2026-12-22
- Decision owner: Engineering
- Related ADRs: ADR-0002, ADR-0004
- Related documents: docs/engineering/unity-client.md §4–5, docs/engineering/testing.md

## Context
"When a match ends and the connection is gone, the win must still count." Reports must survive app restarts, survive logout identity switches, retry with growing delay, and never retry permanent failures forever.

## Decision Drivers
Correctness (no lost wins, no duplicate effects), metro-grade networks, testability without Play mode, no extra packages.

## Considered Alternatives
### A. Atomic JSON file (chosen)
Write-temp-then-rename to app-persistent storage; loaded on startup; owner player ID per entry; max size with drop-oldest + logging. Trivially testable in EditMode; inspectable; no dependencies.
### B. PlayerPrefs
No atomic-write guarantee, platform size limits, wrong durability for must-not-lose data. Rejected.
### C. SQLite
Robust but a package + setup for a few dozen rows. Rejected for this slice.

## Decision
Option A with these rules (D18–D20):
- States `pending → sending → done/pending`; persist before first send, on every change, on app pause.
- Screen token vs session token: leaving the screen never stops the queue; logout cancels in-flight work and the queue re-binds to the next identity (no cross-identity sends).
- A cancelled send stays `pending` and is not a failed attempt.
- Retry: 2 s doubling → cap 300 s, jitter 50–100 % of the delay; timeout 10 s; one report in flight; attempt count persisted; on reconnect/resume wait 0–5 s.
- Retryable: network error, timeout, 408, 429 (honour Retry-After), 5xx, unreadable body, HTTP 200 `status=fail` (transient codes). Permanent (`rejected`, `rejected-late`, `conflict`): remove + log. `alreadyRecorded` = success. 401: pause queue, keep reports.
- No expiry by phone clock; the server rejects late reports (D5). Known limitation: offline past the lock window ⇒ the match does not count.

## Rationale
File+rename gives crash-safe durability with zero dependencies and pure-C# testability; the rule set bounds every failure mode the brief names.

## Consequences
### Positive
- Wins survive restarts/outages; ownership is explicit; permanent failures cannot loop.
### Negative
- Corruption risk reduced (not eliminated) by rename semantics; unbounded growth capped by drop-oldest (oldest win could be lost in pathological multi-day outages).
### Risks
- Concurrency bugs around send/cancel — mitigated by single in-flight report and session checks after every await.

## Implementation Implications
`IReportQueueStore` port in Application; JSON file impl in Infrastructure; `IClock`/`IDelayer` injected; test matrix rows 1–12.

## Validation
EditMode matrix (restart, logout, cancel, late answer, ownership); manual Play-mode restart walkthrough.

## Revisit Conditions
If report volume per device approaches the cap or multi-report throughput matters, re-evaluate SQLite.
