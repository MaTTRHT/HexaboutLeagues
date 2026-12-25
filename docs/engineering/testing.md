# Testing

## 1. Objectives
Prove acceptance criteria from the brief; deterministic (injected clock/delays/random); repeatable from one command; no Play mode required.

## 2. Unity tests (EditMode, Unity Test Framework + NUnit)
Fakes: `FakeClock`, `FakeDelayer` (records delays, no real waiting), `FakeQueueStore` (in-memory or temp file), `FakeApi` (scripted responses incl. lost-response, 500, status-fail, late).

## 3. Match reporting test matrix
| # | Case | Setup | Expected | Test name |
|---|---|---|---|---|
| 1 | Retry reuses same report identity | fail first send, succeed on retry | both sends carry same matchId/body | `Retry_ReusesSameReportIdentity` |
| 2 | Lost response counted once | server records, drops connection; client retries | second response `alreadyRecorded`; queue drains once | `LostResponse_CountedOnce` |
| 3 | Restart recovery | queue persisted, app "restarts" (new store instance from disk) | pending report sends exactly once | `Restart_QueueResendsPendingOnce` |
| 4 | Logout cancels; late answer ignored | cancel during send; response arrives after | queue cancelled for session; late result not applied | `Logout_CancelsAndIgnoresLateAnswer` |
| 5 | Screen exit ≠ queue stop | leave screen mid-send | queue continues (only logout stops it) | `ScreenExit_DoesNotStopQueue` |
| 6 | Cancelled send stays pending | cancel while sending | state back to `pending`, not a failed attempt | `Cancel_KeepsReportPending` |
| 7 | HTTP 200 status=fail not success | `{"status":"fail"}` | surfaced as error, retried per policy | `StatusFail_IsFailure` |
| 8 | Permanent rejection not retried forever | `rejected` / `rejected-late` | removed from queue + logged | `PermanentFailure_RemovedOnce` |
| 9 | Duplicate request | same report sent twice | second is `alreadyRecorded`, no double count | `DuplicateReport_NoDoubleCount` |
| 10 | Queue ownership across users | queue under player A, logout, player B | B never sends A's reports | `Queue_BoundToOwnerAcrossUsers` |
| 11 | 401 pauses queue | server returns 401 | queue paused, reports kept | `Unauthorized_PausesQueue` |
| 12 | Backoff/jitter | sequence of failures | delays 2s→4s→…→300s cap, jitter 50–100 % | `Backoff_GrowsAndCaps` |
| 13 | Envelope + shape validation | malformed data / wrong envelope | typed error to presenter, no crash | `Response_EnvelopeAndShapeValidated` |
| 14 | Remote flag off / no config | `leaguesEnabled:false`; fetch failure with/without cache | hidden / cached value / unavailable state | `Flag_BehaviorPerD16` |

## 4. Backend tests (xUnit, `dotnet test slice/backend/tests`)
| Case | Expected |
|---|---|
| duplicate POST same (matchId, playerId) | success, `alreadyRecorded`, counted once |
| lost-response mode then repeat POST | recorded once, second returns `alreadyRecorded` |
| status-fail mode | HTTP 200 + `status:"fail"` envelope |
| http500 mode | HTTP 500 + `status:"fail"` envelope |
| seed leaderboard | 50 rows, ranks 1..N, points descending |
| config endpoint | HTTP 200 success, `leaguesEnabled` true |
| conflicting claims (both win) | `conflict`; first claimer's provisional points reverted |
| agreeing pair (win+loss) | `confirmed`; winner has 3 pts, not provisional |
| late report (started > 6 h ago) | `rejected-late`, no points |
| missing X-Player-Id | HTTP 401 fail envelope |
| invalid claimedOutcome | HTTP 400 fail envelope |
| claim with `inputs` + hash | accepted; no comparison in the stub |
| malformed `inputs` (missing hash, not an array, non-object entry) | HTTP 400 fail envelope |

## 5. Execution (one batch-mode command)
```
"C:\Program Files\Unity\Hub\Editor\<version>\Editor\Unity.exe" -batchmode -projectPath slice/unity -runTests -testPlatform EditMode -testResults test-results.xml -logFile test-log.txt
```
Backend: `dotnet test slice/backend`. Both must be green before any commit is called done.

Manual end-to-end connection test (start the stub, switch failure modes, what the screen should show): [slice/unity/README_ConnectionTest.md](../../slice/unity/README_ConnectionTest.md).

## 6. Evidence
Real run outputs (`test-results.xml` summaries, stub console logs) go in `ai/evidence/` when cited.

## 7. Manual verification
Play-mode walkthrough: open screen (loading→rows), finish match with each stub mode, restart Play mode with pending report, logout/login switch, flag off. Checklist recorded in the completion report.
