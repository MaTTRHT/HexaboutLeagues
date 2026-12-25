# Hexabout Leagues — backend stub

A test double, not the real backend design (see DESIGN.md). ASP.NET Core minimal API on **.NET 10** (SDK pinned in `global.json`), no third-party runtime packages. State is in memory; restarting wipes it.

## Requirements
- .NET SDK **10** (pinned: `10.0.400`, `rollForward: latestFeature`) — check with `dotnet --version`

## Start
```
dotnet run -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false
```
Listens on **http://127.0.0.1:5080** (fixed). It seeds one league (`L-0001`) with 49 bots; any unknown `X-Player-Id` joins the first league that has room (so the league reaches 50 rows). Extra players beyond 50 get a fresh league.

## What it prints
One line per request: method, path, player, app version, current failure mode, and the POST body (truncated). Plus one `[counted]` line per scoring event with the player's new weekly total — e.g. `[counted] player=p-test match=m-1 win -> +3 provisional, weekly total=35`.

## Endpoints
| Call | Purpose |
|---|---|
| `GET /v1/config` | remote config incl. `leaguesEnabled` |
| `GET /v1/leagues/me/leaderboard` | the player's league, up to 50 rows + `lastWeek` |
| `POST /v1/matches/{matchId}/result` | body `{"claimedOutcome":"win","startedAtUtc":"…Z","inputs":[…],"inputsHash":"…"}`; `inputs`/`inputsHash` optional |

Full shapes: [docs/contracts/api-contract.md](../../docs/contracts/api-contract.md).

## Failure modes (switchable at runtime, per endpoint, without restarting)
| Mode | Behavior |
|---|---|
| `normal` | immediate success |
| `slow` | delays the response (default 10 s — at/above the client's 10 s timeout; see `?seconds=`) |
| `http500` | responds HTTP 500 |
| `status-fail` | HTTP 200 with `"status": "fail"` |
| `lost-response` | **records the result first**, then drops the connection before answering |

Control:
```
GET  /_modes
POST /_modes/{config|leaderboard|result}/{normal|slow|http500|status-fail|lost-response}[?seconds=N]
```
Examples: `POST /_modes/result/lost-response`, `POST /_modes/leaderboard/slow?seconds=12`. The control endpoints are never failure-injected.

## Simulated server rules
- Win = **3 points**, server-side only — the request never carries points (ADR-0001).
- Dedup by `(matchId, playerId)`: a repeat returns state `alreadyRecorded` and changes nothing (ADR-0002).
- A match accepts exactly two claimants; a third gets `rejected`.
- Two agreeing claims (`win`+`loss`) → `confirmed`. Two opposing claims (both `win`/both `loss`) → `conflict`: never scored; the first claimer's provisional points are reverted.
- A match started more than **6 h** before the report arrives → `rejected-late` (simulates the D5 cutoff).
- Missing/invalid `claimedOutcome`/`startedAtUtc` → HTTP 400 `status:"fail"` (`invalid_request`) — treated as permanent by the client.
- Input histories (`inputs` + `inputsHash`) are **accepted and printed only** (`[inputs] … accepted, not stored, not checked`). The hash comparison is launch design for the real backend (DESIGN.md), not stub behavior. Malformed `inputs` → HTTP 400.
- Missing `X-Player-Id` → HTTP 401 (the client pauses its queue, keeping reports).

## Tests
```
dotnet test tests
```
Covers: duplicate counted once; lost-response recorded once (repeat → `alreadyRecorded`); status-fail envelope; HTTP 500 mode; 50-row seeded leaderboard ranked 1..N; conflicting claims revert; late report rejected; agreeing pair confirms; 401 without player header; invalid outcome 400; input history accepted and not checked; malformed input history 400.

## Limitations
Fake identities, single league shape, no persistence, no real verification or anti-cheat. The stub exists to prove client robustness, not production behavior.
