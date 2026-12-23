# DESIGN — Hexabout Leagues
*Initial design for the slice + production shape, not a validated production one.*

## 1. Architecture
```
Unity client (claims only)          API service (stateless)         Worker (jobs)
┌───────────────────────┐   HTTPS  ┌──────────────────────┐        ┌───────────────────────┐
│ Presentation (uGUI)   │ ───────► │ /v1/config           │        │ reset batch (assign,  │
│ Application (queue,   │          │ /v1/leagues/me/...   │  SQL   │ settle, payout) at    │
│  retry, validation)   │          │ /v1/matches/{id}/... │◄──────►│ Monday 00:00 UTC,     │
│ Infrastructure        │          │  scoring + idempotency│        │ 3h lock window        │
│  (HTTP, JSON file)    │          └──────────┬───────────┘        └──────────┬────────────┘
└───────────────────────┘                     ▼                               ▼
                                   ┌──────────────────┐   outbox rows   existing wallet
                                   │ Postgres (1 node)│ ──────────────► add-coins API
                                   └──────────────────┘   (same ref =  (idempotent, auditable)
                                                          once)
```
The server decides results from two client claims, or a single provisional claim confirmed after 24 h / at settlement (ADR-0001). No match server (§8).

## 2. Unity assemblies (one-way deps)
Domain ← Application ← Infrastructure ← Composition; Presentation → Application+Domain.
- `Domain`: league/points/match entities, pure C#, no UnityEngine.
- `Application`: ports (`ILeagueApi`, `IReportQueueStore`, `IClock`, `IDelayer`), queue/retry/presenter logic; Task+CancellationToken (D19).
- `Infrastructure`: UnityWebRequest client (envelope+shape validation, `Abort()` on cancel), atomic JSON file queue (D18).
- `Presentation`: uGUI states per approved wireframe. `Composition`: manual wiring.

## 3. Data model
| Table | Key columns + indexes | Serves |
|---|---|---|
| PlayerLeague | (player_id, week_id) PK unique; idx (league_id, points desc) | leaderboard, rank |
| League | (league_id) PK; tier, week | group of 50 |
| MatchResult | match_id PK; (player_id, match_id) unique idx | claim dedup; opponent lookup |
| MatchInput | (match_id, player_id) PK; inputs hash, flag reason | hash comparison; flagged-match review |
| CoinLedger | payout_id PK; unique (settlement_id, player_id) | audit, exactly-once |
| LeagueSettlement | settlement_id PK; week, league, state | settlement resume |
| WalletOutbox | (payout_id) PK; state, attempts | D3 payouts |
All queries hit week-scoped indexes; nothing scans across weeks.

## 4. API list
`GET /v1/config` · `GET /v1/leagues/me/leaderboard` · `POST /v1/matches/{matchId}/result`. Details: docs/contracts/api-contract.md.

## 5. Compatibility rule
Additive-only: no field removals or meaning changes; breaking changes require `/v2` (ADR-0004). Leagues visibility is remote-config per version/platform (D15/D16); old clients never call these endpoints.
**Addressables (content-only, at launch):** UI prefabs, sprites, data ship as remote content — content fixes skip the store. C# logic cannot (store policy; builds can't load new assemblies), so logic fixes still use the stores with additive APIs keeping old builds alive.

## 6. Reliability and load
- **Cache**: in-process; boards TTL 15 s + eviction on confirmed reports; config TTL 60 s (D14). Upgrade path (>2 instances or >150 rps sustained): eviction pub/sub, then Redis.
- **Off-request work**: reset batch (assignment, settlement, payout outbox, last-week result) runs jittered inside the 3 h lock window (D4–D9).
- **Rate limits**: per player on reports (>30/day flagged); burst limit on leaderboard reads.
- **Idempotency**: reports deduped by (matchId, playerId); payouts keyed by (settlement_id, player_id), wallet same-reference-once (D3).

## 7. Security
- Server decides points and coins; clients send claims plus input histories, never points (ADR-0001/0002).
- API middleware validates identity, logs app version, always uses the envelope.
- The server trusts a claim, not a fact: provisional points exist; money moves only on confirmed results at settlement.
- **Input check (launch):** compare the two claims' input hashes on the second claim. Mismatch → `flagged`, no points, provisional points reverted, review. Inputs are phone-reported, so collusion can fabricate matching histories; only server replay would verify an outcome — deferred.
- Secrets in environment/secret store. Backups: managed Postgres daily + point-in-time; restore tested before launch.

## 8. Chose X, not Y
- **Two-claim provisional scoring, not an authoritative match server** (ADR-0001): real-money safety at ~0 infra cost; match server ≈ $945/mo at push peak, breaking the $500 budget.
- **Outbox + idempotent wallet, not direct payout calls** (ADR-0005): a crash between settlement and payout cannot double-pay or lose money.

## 9. Accepted trade-offs and single points of failure
Single Postgres node (below 60k DAU; HA pair before push); single API+worker host pair (client queue absorbs outages ≤ hours); collusion possible (bounded, monitored); cache staleness ≤15 s (PO accepted).
