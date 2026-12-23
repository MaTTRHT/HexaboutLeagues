# ADR-0004: Old-client compatibility and feature flags
- Status: Proposed
- Date: 2026-12-22
- Decision owner: Engineering
- Related ADRs: ADR-0001
- Related documents: PRD.md §7, OPS.md §3–5, docs/contracts/api-contract.md (compatibility rule)

## Context
Half of players don't update for months; old versions have shown broken screens for weeks, and a forced update once lost players. The remote config already supports per-version, per-platform values. Three Android stores, one takes ~1 week of review; launch is simultaneous.

## Decision Drivers
Never repeat the broken-screen failure; no forced-update losses; one-person ops; simultaneous launch.

## Considered Alternatives
### A. Additive-only API + per-version remote config flag (chosen)
Endpoints never change meaning or remove fields; new fields appended; unknown fields ignored by clients; breaking changes require `/v2`. The `leaguesEnabled` flag ships per app version/platform, so Leagues code can be switched off for any subset.
### B. Versioned paths from day one (`/v1`, `/v2`…)
Free coexistence, but version sprawl for endpoints old clients never call. Rejected for now, reserved as escape.
### C. Per-version remote config alone
Needed anyway (part of A); insufficient without the additive API rule.

## Decision
A. Flag semantics (D16): flag off → Leagues entry hidden; config fetch failure → last cached flag value; no cached value (first launch) → Leagues screen shows "unavailable" rather than hiding; queued reports always keep retrying regardless of flag state — a kill switch never silently drops a pending win.
**Added later (Addressables, content-only):** at launch, UI prefabs, sprites and data ship as Addressables remote content, so content fixes reach players without a store release and work alongside additive APIs. C# logic is not updated this way (store policy; the build cannot load new assemblies), so logic fixes still need a store release. Out of scope for the slice; planned in PRD weeks 6–7.

## Rationale
Old clients see exactly what they see today (no Leagues surface at all), and any half-updated or misbehaving build can be disabled instantly without a store release — the rollback mechanism (OPS.md §4) reuses the same flag.

## Consequences
### Positive
- Broken-screen scenario structurally impossible for Leagues; server can ship first, safely.
### Negative
- Config matrix (version × platform) needs care; stale cache can delay a kill switch by one config TTL (60 s).
### Risks
- A future response-shape change may force `/v2` — the rule reserves it explicitly.

## Implementation Implications
Config endpoint fields (`leaguesEnabled`, tunables); client flag cache + D16 state machine; additive-only rule stated in the contract; rollout gating in OPS.md.

## Validation
Unity tests row 14 (flag behavior per D16); manual: flag off hides entry; kill switch during incident runbook.

## Revisit Conditions
First breaking API need; second server/region introduction (D4) requiring per-server config.
