# Unity client conventions — Leagues slice only

## 1. Scope
Applies to the Leagues slice in this repo only; not a game framework.

## 2. Layers
Domain ← Application ← Infrastructure ← Composition; Presentation → Application (+Domain). Domain is pure C#. Application defines ports; Infrastructure implements them. Composition wires everything (manual, no DI container).

## 3. Assemblies (asmdef)
| Assembly | References | Contains |
|---|---|---|
| Hexabout.Leagues.Domain | — | entities, points rules, no UnityEngine |
| Hexabout.Leagues.Application | Domain | ports, queue/retry/report logic, presenters |
| Hexabout.Leagues.Infrastructure | Application, Domain | UnityWebRequest client, JSON file queue (Domain only to build `LeaderboardEntry` in the response mapper) |
| Hexabout.Leagues.Presentation | Application, Domain | uGUI views, MonoBehaviours |
| Hexabout.Leagues.Composition | all | bootstrapper wiring |
| Hexabout.Leagues.Tests (EditMode) | Domain, Application, Infrastructure | NUnit tests, no Play mode |

## 4. Async work
Task + CancellationToken (D19). Rules:
- Screen token and session token are separate; leaving the screen never stops the report queue — only logout does.
- A cancelled send stays pending and is **not** counted as a failed attempt.
- After every `await`, re-check session and request identity before applying results (late responses change nothing).
- Clock and delays are injected (`IClock`, `IDelayer`); tests never wait in real time.
- No `.Result`, `.Wait()`, `ConfigureAwait(false)` in client code.
- `async void` only at unavoidable Unity event boundaries.
- Unity APIs on the main thread; continuations rely on Unity's SynchronizationContext.

## 5. Match reporting
`Finish Match` (development button) queues a random win/loss with a fresh reportId and matchId; `MatchReportQueue` stamps the signed-in owner, so the client never chooses identity. Queue states: `pending → sending → (settled | pending)`; saved to disk (atomic temp+rename, D18) before the first send and on every change, owner = player ID per entry, one send loop, one report in flight. Only the signed-in player's entries are sent. Retry (D20): 2 s ×2 → cap 300 s, jitter 50–100 %, timeout 10 s, attempts persisted; after a restart every pending entry is sent once before backoff resumes. Terminal states that pop the entry: `provisional`/`confirmed` (accepted), `alreadyRecorded` (success, recounts nothing), `conflict`/`rejected`/`rejected-late` (removed + logged). Retryable: timeout, network error, 408, 429 (`Retry-After`), 5xx, unreadable response, unknown state, HTTP 200 `status:"fail"`. A cancelled send adds no attempt and stays saved; a late answer from an ended session is ignored. 401 pauses the queue (entries kept) until `Resume()`. Screen exit never stops the loop; there is no sign-out UI and no automatic resume after restart. `Reset()` (development) discards all pending reports. Queue changes are logged as a snapshot (reportId, matchId, owner, attempts, due time).

## 6. Networking
UnityWebRequest only in Infrastructure; `Abort()` on cancel. GET responses: envelope check (`status` field) then data-shape validation; a failed or malformed response becomes a typed error the presenter can show. The report queue POSTs through the same client and classifies the raw answer itself (HTTP status, then envelope, then `state` — see api-contract.md); any of the six stub states pops the entry. Headers on every request: `X-Player-Id`, `X-App-Version`, `X-Platform`.

## 7. UI states
uGUI, per approved wireframe: loading / empty / error / normal / offline / flag-off-hidden. Fetch on screen open, on confirmed report, on manual refresh (10 s cooldown); no polling (D11). Last-week global result is static text (D9).

## 8. Memory and performance
No per-frame allocations in at-rest UI (no polling timers); reuse row cells for 50 rows; no LINQ in Update paths. Budgets and measurements: PERF.md.

## 9. Testing
See docs/engineering/testing.md. Logic tests run in EditMode with fakes for clock, network, storage.
