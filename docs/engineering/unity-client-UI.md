# Leagues UI — uGUI vertical slice

Status: design approved (2026-12-23); UI built. Since 2026-12-24 the leaderboard and the feature flag load from the backend stub (§8); `Finish Match` is still the mock. Owner: UI task only.
Parent conventions: [unity-client.md](unity-client.md) (layers, async rules, testing). This document covers the Leagues screen UI and does not replace it.

## 1. Scope
One Leagues screen built with uGUI + TextMeshPro. Leaderboard data and the feature flag come from the backend stub through the API client in Infrastructure; the local mock dataset is no longer wired in (§8).
In scope: header, refresh, scrollable leaderboard, loading/empty/error/success states, `Finish Match` test button, mock report status, GET config + GET my leaderboard, EditMode tests.
Out of scope (not implemented here): auth, real match reporting, queues, retry, rewards, scoring rules. See §8 and §9.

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
| `Hexabout.Leagues.Application` | Domain | `ILeaderboardProvider`, `ILeagueConfigSource` (flag outcome), `LeagueSession` (identity + session token), `IMatchReporter`, `LeaderboardPresenter` (state, refresh sequencing, one-refresh-at-a-time), sorting and rank assignment |
| `Hexabout.Leagues.Infrastructure` | Application | `HttpLeagueApi` (UnityWebRequest GET: identity + app-version headers, 10 s timeout, `Abort()` on cancel, HTTP status then envelope check), `JsonParser` (strict; a missing field is never read as a value), `HttpLeaderboardProvider` + response validation, `HttpLeagueConfigSource` + `PlayerPrefsLeagueFlagCache`. The only place with HTTP. |
| `Hexabout.Leagues.Presentation` | Application, Domain, UnityEngine.UI, Unity.TextMeshPro | `LeaderboardRow`, `LeaderboardListView`, `LeaderboardScreen` (binds presenter state to views), safe-area script |
| `Hexabout.Leagues.Mock` | Application | `MockLeaderboardProvider` (the only copy of the dataset), `MockMatchReporter` |
| `Hexabout.Leagues.Composition` | Application, Infrastructure, Presentation, Mock, Domain | bootstrapper: creates the session and API client, gates the real provider on the feature flag, wires `MockMatchReporter` only |
| `Hexabout.Leagues.Tests` | Application, Infrastructure, Mock, Domain (+ Presentation if needed) | EditMode NUnit tests: sorting/rank, presenter cancellation and stale results, JSON parsing, contract validation of both responses, config fallback, and the HTTP client against a loopback listener |

Direction is one-way: Mock and Presentation never reference each other; Composition is the only assembly that knows both. The mock is wired in Composition only, so swapping it for a real provider in Infrastructure changes no UI code.

MonoBehaviours stay Unity-facing: they render a state they are given and forward button clicks. They do not sort, rank or decide the next state.

## 4. Mock data
Exactly 10 entries, defined once in `MockLeaderboardProvider`:
- stable ids `p-01`…`p-10`, fictional names, fixed point values;
- exactly one entry flagged as the current player.

The provider returns entries unsorted; ordering is the presenter's job so that behaviour is tested independently of the data. No persistence, no real identity.

## 5. Leaderboard states and refresh
States: `Loading`, `Success`, `Empty`, `Error`.

Initial load (screen open): `Loading → Success`, `Empty` (league not started) or `Error`. With the real provider every load is one request; there is no cycle.
A load cancelled by leaving the screen or by sign-out puts the board back as it was, or shows a recoverable error if the first load was cancelled. A result that arrives after cancellation is discarded, never rendered.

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

## 8. API integration
1. **One API client** in `Hexabout.Leagues.Infrastructure`: `HttpLeagueApi` implements GET only (`/v1/config`, `/v1/leagues/me/leaderboard`). It checks the HTTP status, then the envelope `status` (HTTP 200 with `status:"fail"` is a failure), then the `data` shape. Failures are typed and reach the presenter as `LeaderboardResult.Failure` with a message safe to show.
2. **App version:** the `appVersion` field on `LeaguesBootstrapper`, empty meaning `Application.version`. The client adds `X-App-Version` and `X-Player-Id` to every request.
3. **Match reporting:** **not implemented.** `Finish Match` still calls the mock reporter and sends nothing.
4. **Feature flag (D16):** the bootstrapper's `LeagueFlagGate` reads `leaguesEnabled` before every load. Off hides the screen. A failed fetch uses the last value cached in `PlayerPrefs` (keyed by app version); with no cache the gate returns a failure, shown in the Error view.
5. **Session:** `LeagueSession` holds the player ID and the session token. `SignOut()` cancels in-flight requests and blocks sending until a new identity is set. A response is dropped if a token ended or the identity changed while it was in flight. There is no sign-in/out UI and no queue yet (§9).
6. **Identity check:** a leaderboard whose `myRow.playerId` differs from the `X-Player-Id` that was sent is rejected, so one player's board is never shown under another identity.

Introducing Infrastructure moves network access into the client; whether that needs an ADR is an open point (§9).

## 9. Open points
- `unity-client.md` §7 lists offline and flag-off-hidden states; neither has a view. Flag off hides the whole screen; "unavailable" reuses the Error view (decision pending).
- The scene has 10 row cells (built for the mock dataset). A real board has up to 50 rows, so only the top 10 are visible. Cell reuse is a pending UI decision.
- There is no way to sign out or switch identity in the UI, so logout cancellation is covered by tests only.
- The config is re-fetched before every leaderboard load, including each manual refresh.
- A refresh cancelled by leaving the screen surfaces `OperationCanceledException` in the screen's click handler (it does not catch it).
- The README "Try the screen" section describes a League scene and 50 rows that do not exist yet; it needs correcting (not owned by this task's doc).
