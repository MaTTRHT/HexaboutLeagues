# Leagues UI — uGUI vertical slice (mock only)

Status: design approved (2026-12-23); implementation in progress. Owner: UI task only.
Parent conventions: [unity-client.md](unity-client.md) (layers, async rules, testing). This document covers the Leagues screen UI and does not replace it.

## 1. Scope
One Leagues screen built with uGUI + TextMeshPro, driven by a local mock dataset of 10 fake players.
In scope: header, refresh, scrollable leaderboard, loading/empty/error/success states, `Finish Match` test button, mock report status, EditMode tests.
Out of scope (not implemented here): backend, HTTP/API client, auth, remote config, app-version headers, real match reporting, queues, retry, rewards, scoring rules. See §8 for the plan only.

## 2. Screen hierarchy
```
LeaguesScreen            Canvas, CanvasScaler, GraphicRaycaster
└─ SafeArea              RectTransform, insets applied from Screen.safeArea
   ├─ Header             HorizontalLayoutGroup + divider Image
   │  ├─ Title           TMP "Leaderboard"
   │  └─ RefreshButton   Button, label "Refresh"
   ├─ BoardArea          stretched fill; exactly one child view active
   │  ├─ LeaderboardList ScrollRect (vertical) + RectMask2D
   │  │  └─ Viewport
   │  │     └─ Content  VerticalLayoutGroup + ContentSizeFitter
   │  │        └─ LeaderboardRow × N (prefab)
   │  ├─ LoadingView     TMP "Loading leaderboard…"
   │  ├─ EmptyView       TMP "No players on this board yet"
   │  └─ ErrorView       TMP with retry hint
   └─ Footer             VerticalLayoutGroup, anchored to bottom
      ├─ ReportStatusText
      ├─ FinishMatchButton  label exactly "Finish Match"
      └─ SimulationNote     states that no request is sent
EventSystem              EventSystem + InputSystemUIInputModule (project is Input System only)
```
Layout rules:
- CanvasScaler: reference 1080×1920, scale with screen size. Positioning by anchors and layout groups only; no hard-coded screen coordinates.
- Row prefab: rank | name | points | `YOU` tag. Name column has fixed width with truncation/ellipsis so long names cannot move points.
- Current player: different row background **and** a visible `YOU` tag (never colour alone).
- Rows sorted by points descending, ties by player id; rank = position in that order, starting at 1.
- Loading/Empty/Error deactivate the list, so stale rows are never visible. The list is cleared when leaving Success.

## 3. Assemblies
Same set as unity-client.md §3, plus a `Mock` assembly (decision by the owner, 2026-12-23).

| Assembly | References | Contains |
|---|---|---|
| `Hexabout.Leagues.Domain` | — | `LeaderboardEntry`, `LeaderboardState`, `MockReportStatus`. Pure C#, no UnityEngine. |
| `Hexabout.Leagues.Application` | Domain | `ILeaderboardProvider`, `IMatchReporter`, `LeaderboardPresenter` (state, refresh sequencing, one-refresh-at-a-time), sorting and rank assignment |
| `Hexabout.Leagues.Infrastructure` | Application | **Empty in this slice.** Created to match unity-client.md; it receives the API client later (§8). |
| `Hexabout.Leagues.Presentation` | Application, Domain, UnityEngine.UI, Unity.TextMeshPro | `LeaderboardRow`, `LeaderboardListView`, `LeaderboardScreen` (binds presenter state to views), safe-area script |
| `Hexabout.Leagues.Mock` | Application | `MockLeaderboardProvider` (the only copy of the dataset), `MockMatchReporter` |
| `Hexabout.Leagues.Composition` | Application, Infrastructure, Presentation, Mock, Domain | bootstrapper: creates the presenter with the mock provider |
| `Hexabout.Leagues.Tests` | Application, Mock, Domain (+ Presentation if needed) | EditMode NUnit tests |

Direction is one-way: Mock and Presentation never reference each other; Composition is the only assembly that knows both. The mock is wired in Composition only, so swapping it for a real provider in Infrastructure changes no UI code.

MonoBehaviours stay Unity-facing: they render a state they are given and forward button clicks. They do not sort, rank or decide the next state.

## 4. Mock data
Exactly 10 entries, defined once in `MockLeaderboardProvider`:
- stable ids `p-01`…`p-10`, fictional names, fixed point values;
- exactly one entry flagged as the current player.

The provider returns entries unsorted; ordering is the presenter's job so that behaviour is tested independently of the data. No persistence, no real identity.

## 5. Leaderboard states and refresh
States: `Loading`, `Success`, `Empty`, `Error`.

Initial load (screen open): `Loading → Success`. It does not consume the test cycle.

Manual refresh: every click enters `Loading`, then after the delay shows the next outcome in a fixed cycle.
- Cycle for this slice: `Error → Success → Empty → Success → Error …` (first refresh shows Error, second Success, third Empty, then it repeats).

Rules:
- Loading delay is configurable (default 1.5 s) and supplied through an injected delayer; tests never wait in real time.
- A refresh requested while one is in flight is rejected by the presenter; the button is also non-interactable during Loading.
- Error and Empty are recoverable by refreshing.
- No randomness.

## 6. Finish Match (simulation)
`Finish Match` is a test entry point only. It calls `IMatchReporter`, whose mock cycles the status shown in `ReportStatusText`:
`No mock report submitted → Mock result pending → Mock result submitted → Mock submission failed → (repeats)`.
It sends nothing, changes no points, grants nothing and assumes no scoring rule. The note under the button says so on screen. No queue and no retry; no failed-request list is shown.

## 7. Tests (EditMode, no Play mode)
Sorting and rank assignment; populated dataset has exactly 10 entries and one current player; initial load is Loading then Success; three consecutive refreshes end in Error, Success, Empty; the fourth returns to Error; refresh during Loading is rejected; Empty and Error expose no rows; Finish Match cycles the mock status; Core-equivalent assembly has no UnityEngine reference.
Visual checks (layout, safe area, scrolling, highlight) require Play mode and are reported separately from test results.

## 8. Future API integration — PLAN ONLY, NOT IMPLEMENTED
1. **One API client** in `Hexabout.Leagues.Infrastructure`, implementing the same `ILeaderboardProvider` and `IMatchReporter` ports. It sends the request, classifies transport/HTTP failures, validates body shape, then checks the envelope `status`. HTTP 200 with `status:"fail"` is a failure. It returns a typed result; the presenter maps it to the existing states, so the screen does not change.
2. **App version:** a single app-version source in Composition, passed to the client, which adds `X-App-Version` to every request. No UI component handles versioning.
3. **Match reporting:** the button submits a claim only — never points or coins. The client reports the returned state (`provisional`, `confirmed`, …) in the reserved status area.
4. **Feature flag:** `leaguesEnabled` from `/v1/config` is read in Composition, which hides the screen when false.

Introducing Infrastructure and changing ownership or trust boundaries will need an ADR at that time.

## 9. Open points
- `unity-client.md` §7 lists offline and flag-off-hidden states; neither is in this slice.
- The README "Try the screen" section describes a League scene and 50 rows that do not exist yet; it needs correcting once the screen is built (not owned by this task's doc).
