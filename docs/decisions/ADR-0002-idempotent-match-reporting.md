# ADR-0002: Idempotent match reporting
- Status: Proposed
- Date: 2026-12-22
- Decision owner: Engineering
- Related ADRs: ADR-0001, ADR-0003
- Related documents: docs/contracts/api-contract.md, docs/engineering/testing.md

## Context
Matches are reported over unreliable networks (metro play). A send can fail after the server processed it (lost response), and clients retry. Without idempotency every retry double-counts; with a weak one, legitimate retries get rejected.

## Decision Drivers
Correctness (exactly-once scoring), bad-network reality, simple client logic, old-client compatibility.

## Considered Alternatives
### A. Client-generated nonce per send
New identity per attempt → duplicates counted. Rejected.
### B. Server-side dedup on stable match identity (chosen)
Dedup key `(matchId, playerId)`; `matchId` is server-issued per match and reused by the client across retries, restarts and app updates. Repeats return `alreadyRecorded` (success) and change nothing.
### C. Client-side "sent" flag before the send
A crash between flag and send loses the result. Rejected.

## Decision
Option B, with the report payload carrying no points or coins — only `{playerId, matchId, claimedOutcome, startedAtUtc}` plus the optional input history and its hash. Scoring happens server-side only (ADR-0001).

## Rationale
A stable, server-meaningful identity makes retries safe regardless of how many happen; `alreadyRecorded` as success makes client state machines trivial (no special-casing).

## Consequences
### Positive
- Any number of retries ⇒ exactly one effect; survives restarts (same matchId reloaded from queue).
### Negative
- Requires the server to issue match IDs (small change to match flow).
### Risks
- A tampered client could invent matchIds — bounded by server validation (match exists, belongs to the pair, time window), not eliminated.

## Implementation Implications
Unique index `(player_id, match_id)`; POST response states per contract; client queue persists matchId; backend stub dedup + lost-response mode; test matrix rows 1, 2, 9.

## Validation
Backend dedup/lost-response tests; Unity tests 1, 2, 9.

## Revisit Conditions
If real authentication replaces fake headers, revisit key composition (account id + match id).
