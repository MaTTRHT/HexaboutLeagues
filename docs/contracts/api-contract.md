# API contract — Hexabout Leagues (slice contract, aligned with the stub)

## Envelope (every response, including HTTP 200 failures)
```json
{"status": "success" | "fail", "data": ..., "message": "..."}
```
HTTP 200 + `"status":"fail"` is a failure. Clients must always inspect the envelope, never assume status codes alone.

## Headers (every call)
| Header | Meaning |
|---|---|
| `X-Player-Id` | fake player identity (slice stand-in for real auth) |
| `X-App-Version` | client app version, semver string, sent on every request |
| `X-Platform` | client platform string (Unity `Application.platform`); informational |

`X-Platform` was added when the report queue landed: the identity and version headers already carry the trust-relevant facts, so platform rides along informational until per-platform config needs it.

## Endpoints

### GET /v1/config
Remote config. Leagues keys at minimum:
```json
{"status":"success","data":{
  "leaguesEnabled": true,
  "leagues": { "weekResetUtcDay":1, "lockHours":3, "clientCutoffHours":2.5,
               "singleClaimConfirmHours":24, "retryFirstSeconds":2, "retryCapSeconds":300 }
},"message":""}
```
Tunables may change any time; clients must not hardcode them.

### GET /v1/leagues/me/leaderboard
```json
{"status":"success","data":{
  "leagueId":"L-1a2b","tier":"Gold","weekId":"2026-W52","endsAtUtc":"2026-12-28T00:00:00Z",
  "lockUntilUtc": null,
  "myRow": {"playerId":"p-me","name":"you","points":980,"rank":2,"provisional":false,"movement":"up"},
  "rows":[ /* up to 50 rows, same shape as myRow, rank 1..N ascending */ ],
  "lastWeek": {"rank":203,"percentile":4.8}
},"message":""}
```
Empty state: `"rows": []` with `leagueId` still set (league starts Monday). `provisional: true` marks points from single claims not yet confirmed. `movement`: `"up"|"down"|"same"` since last snapshot.

### POST /v1/matches/{matchId}/result
The request never carries points or coins — only a claim.
```json
{"claimedOutcome":"win","startedAtUtc":"2026-12-21T18:04:11Z",
 "inputs":[{"t":1203,"p":"a","a":"swap:3,4"}], "inputsHash":"sha256:9f2c…"}
```
The client's report queue also sends `reportId`, `opponentId`, `outcome` and `finishedAt` alongside the fields above; the stub ignores them. Reason: the slice keeps the stub untouched (decision 2026-12-25), so the queue's identity fields ride along and the stub reads `claimedOutcome`/`startedAtUtc` only.
`matchId` is issued by the server per match (path). Response `data`:
```json
{"state":"provisional","pointsAwarded":0,"leaguePoints":980}
```
| state | Meaning | Client effect |
|---|---|---|
| `provisional` | counted now, single claim, not confirmed | points shown as provisional |
| `confirmed` | both claims agree | normal points |
| `alreadyRecorded` | duplicate (matchId, playerId) | **success**; no further retry |
| `conflict` | opposing claims disagree | flagged; report considered settled; no retry |
| `rejected-late` | arrived after the week cutoff | **permanent**; queue drops it |
| `rejected` | invalid claim (bad match, wrong player, malformed) | **permanent**; queue drops it |
| `flagged` | input histories of the two claims differ (launch behavior, §Input histories) | settled; no retry, no points |

## Input histories
- `inputs` (optional) is the list of moves this phone saw, for both players: `t` = ms since match start, `p` = `"a"` or `"b"`, `a` = the move. `inputsHash` (optional, required when `inputs` is present) is a SHA-256 over a canonical encoding of the list that both clients must produce identically.
- `inputs` without `inputsHash`, an entry that is not an object, or more than 5,000 moves → HTTP 400 `invalid_request`.
- **Stub (slice):** accepts, prints the count and stores nothing. No comparison is made.
- **Real backend (launch):** on the second claim for a match, compare the two hashes. Equal → normal confirm/conflict logic. Different → `flagged` for both players, the first claim's provisional points are reverted, the match is stored for review. Clients before this field existed send no inputs: those matches skip the comparison.
- The server does not replay inputs at launch, so a consistent fabricated history still passes.

## Error classification (drives the client retry policy, D20)
| Condition | Retry? |
|---|---|
| network error, timeout (10 s), HTTP 408/429 (honour `Retry-After`), 5xx, unreadable response body | yes, backoff 2 s ×2 → cap 300 s, jitter 50–100 % |
| HTTP 200 `status:"fail"` with transient code (`server_busy`) | yes |
| HTTP 400 `invalid_request` (malformed claim) | **no** — permanent, remove + log |
| HTTP 401 | **no** — pause queue, keep reports |
| `rejected`, `rejected-late`, `conflict` | **no** — remove + log; `alreadyRecorded` = success. The client pops a queued report on **any** of these states — accepted, duplicate-as-success, or permanent refusal — so the next report can send |

## Idempotency
Server deduplicates by `(matchId, playerId)`: a repeat returns `alreadyRecorded` and changes nothing. Client reuses the same matchId across retries and restarts.

## Compatibility rule
Additive-only: fields are appended, meanings never change; breaking changes require `/v2` paths (ADR-0004). Unknown fields must be ignored by clients.

## Security note
These examples use fake identity headers. They are not production authentication or anti-cheat; the server-side claim validation is simulated in the stub.
