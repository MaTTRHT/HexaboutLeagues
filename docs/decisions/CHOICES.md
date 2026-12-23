# Choices — decision log from Phase 1 gates
| # | Decision | Date | ADR / doc |
|---|---|---|---|
| D1 | Both phones claim; provisional points at once; confirmed by matching claim or 24 h window. Authoritative match server (D) kept as documented escalation path with measurable triggers. | 2026-12-22 | ADR-0001 |
| D2 | Single/conflicting claims: 24 h window; conflicts frozen + flagged, never auto-scored. | 2026-12-22 | ADR-0001 |
| D3 | Coin payout via outbox row + worker calling existing wallet with stable reference (same ref adds once). | 2026-12-22 | ADR-0005 |
| D4 | Week reset: one fixed boundary per server (Monday 00:00 UTC today); all players on a server share it. | 2026-12-22 | ADR-0005 |
| D5 | 3 h lock at reset; client cutoff 2.5 h; server finalizes in last 30 min; late reports ignored; server-time only, never phone clocks. | 2026-12-22 | ADR-0005 |
| D6 | 5 tiers; top 10 / bottom 10 of 50 move weekly; top 10 earn coins via server-side add-coin at reset; relegation only from groups > 25 players. | 2026-12-22 | ADR-0005 |
| D7 | Rewards: rank-spread within group; amounts in remote config; placeholders until economy owner validates. | 2026-12-22 | ADR-0005 |
| D8 | Groups of 50 pre-assigned at reset (active in last 2 weeks); assignment batch jittered inside lock window. | 2026-12-22 | ADR-0005 |
| D9 | Global rank: previous-week result only ("#203 last week" / "top 5%"), computed once at reset, static all week. Exact live global rank out of scope. | 2026-12-22 | ADR-0005 |
| D10 | Friends not in MVP (no friend data exists in backend); view-only ≈ 2–3 wks if ever built, challenges +1–2 wks. | 2026-12-22 | PRD |
| D11 | Leaderboard fetch on open, on confirmed report, manual refresh; no polling. | 2026-12-22 | unity-client.md |
| D12 | Real backend: one API service + one worker (described in DESIGN.md only, not built). Stub = 3 endpoints, in-memory, failure modes. | 2026-12-22 | DESIGN.md |
| D13 | Hosting (agent's call): DigitalOcean, single-node managed Postgres + API droplet + worker droplet at launch; prices to verify and date; HA trigger in OPS.md. | 2026-12-22 | DESIGN.md, OPS.md |
| D14 | Cache: in-process, boards TTL 15 s + eviction on confirmed reports, config TTL 60 s; upgrade path documented (pub/sub eviction → Redis). | 2026-12-22 | DESIGN.md |
| D15 | Old clients: additive-only API + Leagues flag via per-version/per-platform remote config; versioned paths reserved. | 2026-12-22 | ADR-0004 |
| D16 | Flag off → hide; fetch failure → last cached value; no cache → "unavailable" state; queued reports always keep retrying regardless of flag. | 2026-12-22 | ADR-0004 |
| D17 | uGUI; approved wireframe with loading/empty/error/normal/offline states. | 2026-12-22 | unity-client.md |
| D18 | Queue storage: atomic JSON file (temp+rename), owner bound per entry, max size + drop-oldest with logging. | 2026-12-22 | ADR-0003 |
| D19 | Task + CancellationToken; client async rules (separate screen/session tokens, no .Result/.Wait/ConfigureAwait(false), injected clock/delays, UWR in Infrastructure with Abort()). | 2026-12-22 | ADR-0003, unity-client.md |
| D20 | Retry: 2 s ×2 → cap 300 s, jitter 50–100 %; timeout 10 s; retry on net/timeout/408/429(Retry-After)/5xx/unreadable; permanent removed+logged; alreadyRecorded=success; 401 pauses queue; no expiry by phone clock; resume retry 0–5 s; attempts persisted; one in flight. Limitation: offline past lock ⇒ match doesn't count. | 2026-12-22 | ADR-0002, ADR-0003 |
| D21 | Stub: ASP.NET Core minimal API, .NET 10 LTS pinned via global.json, no third-party packages; runtime-switchable per-endpoint failure modes; lost-response records then drops; dedup by (matchId, playerId); logs requests + counted results; dotnet test; Unity Allow-HTTP enabled for local dev. | 2026-12-22 | testing.md, README |
| D22 | CI: GitHub Actions + GameCI; tests required, builds per platform/store variant. | 2026-12-22 | OPS.md |
| D23 | Server-first ship, staged store rollout, flag-on-by-percentage, rollback = flag off + compatible server + additive DB steps; forced updates only for security/legal/ledger integrity. | 2026-12-22 | OPS.md |
| D24 | On-call: P1 pages (ledger mismatch, reset/settlement stalled 30 min, API errors >5 %/5 min with min count, uptime check), P2 same-day, P3 weekly; automatic mitigations; no backup contact (best-effort nights); SLOs not SLAs; thresholds are starting guesses. | 2026-12-22 | OPS.md |
| D25 | Addressables for content-only updates at launch (prefabs, UI, sprites, data) alongside additive APIs; C# logic still needs a store release. Out of scope for the slice; in the 12-week plan. | 2026-12-22 | ADR-0004, PRD |
| D26 | Input histories: both phones submit the moves they saw plus a hash. Stub only accepts and prints them (A); real backend compares hashes on the second claim and flags mismatches (B); server replay deferred. | 2026-12-22 | ADR-0001, api-contract.md |
| D27 | D12 re-confirmed: one API service + one worker, not serverless. | 2026-12-22 | DESIGN.md |
