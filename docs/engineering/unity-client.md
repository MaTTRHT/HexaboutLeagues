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
Queue states: `pending → sending → (done | pending)`; cancelled sends return to `pending`. Written to disk (atomic temp+rename, D18) before first send attempt, on every state change, and on app pause. Owner = player ID stored per entry; on logout, in-flight work is cancelled and the queue is reloaded from disk for the next identity. Retry (D20): 2 s doubling → cap 300 s, jitter 50–100 %, timeout 10 s, one report in flight at a time, attempt count persisted. Permanent (`rejected`, `rejected-late`, `conflict`) → remove + log; `alreadyRecorded` → success. 401 → pause queue, keep reports. On reconnect/resume: retry after 0–5 s random.

## 6. Networking
UnityWebRequest only in Infrastructure; `Abort()` on cancel. Every response: envelope check (`status` field) then data-shape validation; a failed or malformed response becomes a typed error the presenter can show. `X-App-Version` on every request. Known server codes map to contract states (see api-contract.md).

## 7. UI states
uGUI, per approved wireframe: loading / empty / error / normal / offline / flag-off-hidden. Fetch on screen open, on confirmed report, on manual refresh (10 s cooldown); no polling (D11). Last-week global result is static text (D9).

## 8. Memory and performance
No per-frame allocations in at-rest UI (no polling timers); reuse row cells for 50 rows; no LINQ in Update paths. Budgets and measurements: PERF.md.

## 9. Testing
See docs/engineering/testing.md. Logic tests run in EditMode with fakes for clock, network, storage.
