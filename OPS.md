# OPS — Hexabout Leagues

## 1. Observability
**Server:** availability, latency, HTTP failures, business `status=fail` counts, validation rejections, duplicate-report rate, queue depth/age, DB connections, settlement duration/failures, ledger mismatches (ledger vs wallet sums). **Client:** crash + ANR rate, failed calls by type, report queue depth and oldest pending, retry counts, leaderboard load failures, app-version mix. Never log tokens or secrets. Structural logs, one line per request: method, path, app version, outcome.

## 2. Service levels (SLOs, not SLAs; thresholds are starting guesses to tune post-launch)
- 99.5 % availability of League read APIs per rolling month.
- 99 % of League screen openings usable within 3 s (cached/offline counts as usable; endless spinner does not).
**What wakes me (P1):** ledger mismatch; reset or settlement stalled 30 min; API errors (5xx or unexpected `status=fail`) > 5 % for 5 min above a minimum request count; external uptime check failing. **P2 (same day):** slow leaderboard; outbox oldest item > 1 h; spike in rejected/conflicting claims. **P3:** weekly review. No backup on-call contact currently (ask PO); night response is best effort.

## 3. Pipeline (commit → players)
Static checks → backend `dotnet test` → Unity compile check → EditMode tests in batch mode (GitHub Actions + GameCI, D22) → builds per platform and store variant (Android split per store; iOS unsigned on CI) → store review submitted early → staged rollout → monitor → flag on.

## 4. Rollback
A store binary cannot be recalled: rollback = remote flag off (feature invisible, D16) while the server stays compatible with every shipped client. Server releases revert independently; DB changes are additive, backward-compatible steps (expand → migrate → contract later). Clients retry and queue through server downtime. Remote content (Addressables, planned) is rolled back by pointing clients at the previous content build; it cannot fix C# logic.

## 5. Forced updates
Only for security, legal or coin-ledger integrity emergencies; smallest affected version range; never for crash rate or features alone. Reason must be written down.

## 6. Runbooks
- **Results not processing:** check validation rejections, queue age/depth; classify transient vs permanent; no manual replay without idempotency checks.
- **Wrong coin rewards:** pause payouts (automatic on ledger mismatch), inspect ledger + settlement, reconcile by unique payout reference, keep evidence.
- **Leaderboard down:** check API latency, DB, cache; serve cached boards; slow refresh or flag off remotely; clients degrade to offline state.

## 7. On-call
One person + push alerts for P1 only. Automatic mitigation first: client queue/retry (D20), ledger-mismatch payout pause, resumable reset jobs, wallet retries reusing the same reference. Outage overlapping the 3 h lock: hold settlement and extend the acceptance window (consistent with D5).

## 8. Upkeep
Unity/SDK upgrades away from feature work, gated by compile + EditMode + compatibility tests and a staged rollout. Watch build size and store policy deadlines (e.g. target API level); quarterly. Each Addressables content build is checked against every live app version before release.
