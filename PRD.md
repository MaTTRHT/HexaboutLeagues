# PRD — Hexabout Leagues

## 1. Objective and core loop
A weekly competitive ladder for ~60k daily players. **Core loop:** play a 1v1 match → client reports claim + input history (never points) → server checks, scores, board moves → week end: top 10 of each 50-player league win coins and promote, bottom 10 relegate. Wins survive bad networks; nothing about money is decided by the phone.

## 2. MVP scope
**Must:** leagues of 50, live leaderboard; match reporting safe on bad networks (queue, growing-delay retry, exactly-once effect, restart survival, cancellation on logout/screen-exit, late-response safety); loading/empty/error/offline states + manual refresh; remote flag; app version on every call; server-side points and coins; iOS + 3 Android stores in one quarter.

**Should:** Addressables content updates; input-history cheat check; last-week global result computed at reset; tier labels and promotion/relegation markers.

**Won't:** authoritative match server; friends or challenges; exact live global rank; polling/sockets; real auth; client-side scoring. Not in the slice: Addressables and the input check — the stub only accepts inputs.

## 3. Assumptions
- 8 matches/active player/day (given). Coin amounts are placeholders until economy sign-off; remote config.
- One server; week resets Monday 00:00 UTC for all its players (D4).
- A match counts once by (matchId, playerId); server time only (D5).
- Old clients never claim: single claims stay provisional 24 h or until the opponent confirms (D1/D2).
- Addressables ships prefabs/UI/data remotely; content fixes skip the store, C# fixes don't.
- Both phones submit input histories; hash mismatch flags the match. Collusion stays possible; bounded by flags and caps.

**Unsafe request, challenged:** the PO asked to let the client add points and coins itself. Refused — the client is attacker-controlled; the server scores and pays (ADR-0001). ~2 extra build days.

## 4. Open questions
- Staged rollout support on all three Android stores?
- Economy owner sign-off on reward tables.

## 5. Deferred (cut and cost)
| Cut | Cost |
|---|---|
| Authoritative match server | No true anti-cheat; trigger in ADR-0001 |
| Server input replay | Outcome cross-checked, not verified; weeks of work |
| Friends/challenges | No friend data today; view-only ≈ 2–3 weeks, challenges +1–2 |
| Exact live global rank | Last-week result only |

## 6. 12-week plan
| Week | Work |
|---|---|
| 1–2 | Contract, server scoring/settlement design, backend API; input format + hash rule |
| 3–5 | Client reporting: queue, retry, idempotency, EditMode tests |
| 6–7 | Leaderboard UI, states, remote flag; Addressables pipeline (~2–3 d); cutover |
| 8 | Settlement + wallet outbox; input-hash check; hardening |
| 9 | **Cut line** — ship weeks 1–8 minus "Should": Addressables, last-week result, tier markers drop |
| 10 | Closed beta; store review early (one store takes ~1 week) |
| 11 | Store review; staged rollout 10%→50%, flag off |
| 12 | Flag on by percentage; 100%; monitoring |

## 7. Release strategy
Server ships first, backward-compatible (ADR-0004). Staged store rollout; flag off until the staged build is green, then on by percentage. Content fixes via Addressables. Rollback = flag off; forced updates only for security/legal/ledger-integrity.
