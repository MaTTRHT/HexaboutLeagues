# ADR-0001: Server-authoritative league state and result validation
- Status: Proposed
- Date: 2026-12-22
- Decision owner: Engineering
- Related ADRs: ADR-0002, ADR-0005
- Related documents: PRD.md (unsafe-request challenge), DESIGN.md §1, docs/contracts/api-contract.md

## Context
Matches are peer-to-peer; both phones know the result, but the backend cannot verify it. Coins are real money. The PO asked to let the client add points and coins itself — refused: a tampered client could mint points and money. No authoritative match server exists; the studio could build one but at real cost (~$945/mo at push peak, weeks of work). About half of players are on old versions that never send a claim.

## Decision Drivers
Correctness, security (real-money integrity), cost (<$500/mo), player trust, launch deadline.

## Considered Alternatives
### A. Trust the winner's claim
Simplest; one claim = free points/coins. Rejected: trivially cheatable.
### B. Two claims, provisional then confirmed (chosen)
Winner claims → provisional points at once → opponent's claim confirms, or a 24 h window passes. Conflicts frozen + flagged, never auto-scored.
### C. Points only after both claims agree
Strongest guarantee without a match server, but old clients never claim — most wins would never appear. Rejected.
### D. Authoritative match server
True fix; breaks the budget and the deadline. Deferred with triggers.

## Decision
Option B. The server computes all points and coins from claims it validates (match exists, both players belong, no duplicate by (matchId, playerId), server-time recency). Single claims are provisional and confirm after 24 h or at settlement; conflicting claims are flagged for review and score nothing.
**Added later (input histories):** both phones also submit the moves they saw for both players and a hash of them. At launch the server compares the two hashes when the second claim arrives: different → the match is `flagged`, scores nothing and goes to review; the first claim's provisional points are reverted. The stub only accepts and prints the inputs; the comparison is design for the real backend (PRD week 8).

## Rationale
Two independent claims beat one; provisional scoring keeps the real-time feel; the grace window absorbs old clients and offline winners. Coin payouts only ever settle from confirmed results, so money is safe even when points are provisional.

## Consequences
### Positive
- Client tampering yields no points/coins; duplicates impossible via idempotency.
- Launch-compatible with the existing P2P game and old clients.
### Negative
- Provisional points can be wrong for up to 24 h.
- Collusion (two agreeing clients) still cheats points; bounded by flags/caps, never touches money unless confirmed.
### Risks
- Claim-farming pairs of friends; replay of stale matches. Mitigations: one-time server-issued match IDs, weekly caps, anomaly flags.
- Input histories are still phone-reported: colluding clients can submit matching fabricated histories, and a cheater can send no inputs at all (pre-input clients skip the check). The server does not replay inputs, so an outcome is cross-checked, not verified. Server replay needs a copy of the game rules and is deferred.

## Implementation Implications
POST /v1/matches/{matchId}/result states (provisional/confirmed/alreadyRecorded/conflict/flagged/rejected/rejected-late); server-side validation rules; MatchResult unique index; MatchInput table for hashes and flagged matches; settlement consumes confirmed results only.

## Validation
Backend tests: dedup, lost-response, status-fail; client tests: matrix rows 1, 8, 9.

## Revisit Conditions
Move to option D (authoritative match server) if measured fraud causes: (a) confirmed fraudulent payouts above an agreed threshold, (b) player-visible integrity damage (complaints, refunds, store risk), or (c) fraud above a few percent of settled matches — then compare fraud cost vs ~$945/mo + multi-week build.
