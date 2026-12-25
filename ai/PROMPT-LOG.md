# PROMPT-LOG — the 5–10 prompts that mattered

| # | Prompt (short) | What I got | Accepted | Rejected / corrected | How I found the problem |
|---|---|---|---|---|---|
| 1 | (After planning and understanding the project)
ok nice. i am creating unity project myself, start the backend stub 
|
|
|
Starting Phase 4, step 2 (backend stub) per the approved build order. First, environment check:

.NET 10 SDK (10.0.400) is installed — good, matches D21. Writing the stub:

Two fixes to the store I caught on review (a `First()` that throws when all leagues are full, and the banner counting only joined players):

Now the tests:

One bogus assertion slipped into the seed test (`leaguesEnabled` belongs to `/v1/config`, not the leaderboard payload — `GetProperty` would throw). Removing it:

The stub project globs `tests/**/*.cs` into its own compilation (default SDK globbing). Excluding the tests folder from the stub project:

The test project (plain SDK) doesn't reference the ASP.NET Core framework — adding a framework reference:

The type is available now but the namespace import is missing in the test file:

6 pass, 5 fail — every POST-result response comes back with an empty body, so the handler is throwing and the exception is invisible because I cleared all logging providers. Re-enabling console logging at Warning level (also better for the stub long-term), then reproducing live:

No `[counted]` line and no exception logged — the endpoint is throwing between body parse and counting. Adding an explicit unhandled-exception log to the middleware (useful for the stub permanently anyway), then re-running:

`RoundtripKind` combined with `AdjustToUniversal` is an invalid style combination. Fixing the parse and normalizing Kind:

All 11 backend tests pass. Quick live sanity check of runtime mode switching (the grader's manual path), then the README:

Mode switching works live (slow mode at 2 s ⇒ GET took 2.07 s, no restart). Writing the stub README and the two doc touch-ups:

**Backend stub done.** Report:

**Implemented** — `slice/backend/`: minimal API on .NET 10 (SDK pinned `10.0.400` in `global.json`), fixed port **5080**, zero runtime packages.
- `Program.cs` — 3 API endpoints + `GET/POST /_modes` control; outermost middleware prints every request (method, path, player, app version, mode, body) and applies the failure mode per endpoint; `lost-response` for POST **records the result, then drops the connection before answering**; unhandled exceptions are logged with stack trace.
- `Store.cs` — in-memory leagues; seed 49 bots (deterministic names/points 900→36), unknown players join the first league with room → always 50 rows; server-side scoring (win = 3 pts); dedup by `(matchId, playerId)` → `alreadyRecorded`; two-claim confirm/conflict (conflicts revert provisional points — never scored, per D2); late threshold 6 h → `rejected-late`; third claimant on a match → `rejected`.
- `FailureModes.cs` — per-endpoint `normal/slow/http500/status-fail/lost-response`, runtime-switchable, slow delay configurable (`?seconds=`), no restart.
- `tests/` — 11 end-to-end tests against the real app on a dynamic port.

**Tests actually run:** `dotnet test tests` → **11/11 passed** (duplicate counted once; lost-response recorded once + repeat `alreadyRecorded`; status-fail; http500; 50-row ranked seed; config flag; conflict revert; agreeing pair; late rejection; 401; invalid outcome 400). Live check: mode switch took effect mid-run (slow 2 s ⇒ GET 2.07 s, no restart).

**Decisions affected:** D21 implemented as specified; ADR-0001/0002 behavior mirrored in the stub.

**Doc updates:** `docs/contracts/api-contract.md` — added the HTTP 400 `invalid_request` = permanent row (the stub surfaced that the contract didn't classify 400s); `docs/engineering/testing.md` — backend table now matches the 11 real tests; root README + new [slice/backend/README.md](C:\Users\mraha\Documents\NoaGames\HexaboutSonnet\slice\backend\README.md) document start, modes, simulated rules, and the stub's limitations.

**Assumptions/limitations:** win=3 pts and 6 h late threshold are stub-simulation constants (documented); lost-response sends headers then aborts, so clients see a connection reset with no body — matches D21's "record first, then drop".

**Next:** when your Unity project is ready in `slice/unity/`, I'll add the Leagues assemblies (Domain → Application → Infrastructure → Presentation → Composition) and the EditMode tests, in that order. If you tell me the exact Unity patch you installed (e.g. `6000.0.xx f1`), I'll pin it in the README. 
|
I want you to change some assumptions about the project and change files that need change (e.g. PRD.md), also ask me what you plan to change and why so i can confirm what you're doing, 
- add the assumption to the plan that we can use Addressables (Addressable Asset System) to update clients without player going to update the entire game from store and this works along side the backward-compatible APIs together perfectly, we can update the client for small updates and keep APIs up to date without much work from the player most of the time. also this is out of scope for the current week vertical slice and it'll be only in design for the 12week plan
- since the game is a p2p puzzle game, I assume there'll be inputs from both players and since we dont plan to use an authoritative game server for the launch week (probably serverless), we can also use a history of inputs per match of both players to be submitted by them so we can work around them and build a cheat check system around the inputs (yes it is still possible to cheat but a lot harder and we can flag the suspicious matches easier) |
________________



| 2 | (starting line for UI on unity side (big prompt with details)) 
|
# Task: Build the Unity Leagues UI — uGUI Only

Act as a senior Unity UI engineer. Your task is to implement the **Leagues UI vertical slice only**, using **Unity uGUI and Unity MCP**. check [AGENTS.md](./AGENTS.md) [PRD.md](./PRD.md) [DESIGN.md](./DESIGN.md) and what [INDEX.md](./docs/INDEX.md) tells you to look at.

This is an incremental implementation task. You must inspect the existing project, propose a plan, report progress, and obtain my approval at reasonable milestones before continuing.

## 1. Scope and hard restrictions

Build a functional Leagues UI using:

- Unity uGUI (`Canvas`, `RectTransform`, `ScrollRect`, `Button`, `Image`, `LayoutGroup`, etc.).
- TextMeshPro for UI text, if it is already available in the project.
- Unity MCP for inspecting and interacting with the Unity project, scene hierarchy, and components.
- A local mock dataset containing exactly **10 fake players**.

**Do not connect to a backend. Do not make HTTP requests. Do not implement authentication, networking, actual match reporting, persistence, or a real retry queue.**

Do not use:

- UI Toolkit.
- Third-party UI frameworks.
- Web views.
- A backend or external service.
- Real player data.
- An unnecessarily complicated architecture.

Do not install packages or modify project-wide settings without asking me first.

The goal is a clean, functional UI that can later be connected to the Leagues application/backend logic.

## 2. Required approval workflow

You must work in stages. **Do not proceed to the next major stage until I approve it.**

Do not ask for approval for every individual line of code or trivial adjustment. Group related work into reasonable milestones.

For each stage, report:

1. What you inspected or completed.
2. What files, GameObjects, components, or assemblies you created or changed.
3. Important implementation decisions.
4. Verification performed and its actual results.
5. Problems, uncertainties, or deviations from the plan.
6. What you propose to do next.

Then stop and ask for approval.

Never claim something was tested or verified if you did not actually test it.

### Stage 0 — Inspect the existing project (no modifications)

Use Unity MCP to inspect the project.

Identify:

- Unity version.
- Existing scenes and the likely scene for this UI.
- Whether uGUI and TextMeshPro are available.
- Existing Canvas/EventSystem setup.
- Existing folder and assembly structure.
- Existing naming conventions and UI style.
- Any existing Leagues-related code that should be reused.

Do not create, modify, or delete anything during this stage.

Report your findings and propose a concise implementation plan. Ask for my approval.

### Stage 1 — Propose the UI and architecture

Before implementing anything, propose:

- UI layout and hierarchy.
- GameObject/component structure.
- Assembly boundaries and dependency direction.
- Mock data structure.
- Leaderboard state-management approach.
- How the UI will communicate with its mock data provider.
- How the future API integration will fit into the architecture without being implemented now.

Include a proposed hierarchy tree and a list of files/assemblies you intend to create or modify.

Ask for my approval before proceeding.

### Stage 2 — Create the UI structure

After approval, create the Canvas and UI hierarchy using Unity MCP.

Implement the visual structure, layout, anchors, scrolling, and reusable leaderboard rows.

Do not implement the full mock-state behavior yet.

Report the result and ask for approval.

### Stage 3 — Implement the mock data and UI behavior

After approval, implement the local mock dataset, state handling, refresh behavior, and Finish Match test interaction.

Keep the UI separate from the underlying leaderboard state/data logic.

Do not implement networking or future backend logic.

Report the result and ask for approval.

### Stage 4 — Verification and cleanup

After approval:

- Verify all UI states.
- Verify refresh behavior.
- Verify the current player's row is highlighted.
- Verify the Finish Match button.
- Verify scrolling and layout responsiveness.
- Run relevant EditMode tests without requiring Play Mode.
- Inspect the final scene hierarchy and code dependencies.
- Fix any issues found.

Use Play Mode for visual verification only when necessary and report when you enter it.

Report actual test results, remaining limitations, and the final structure.

## 3. UI requirements

Create one Leagues screen with the following layout.

### A. Header and leaderboard

At the top:

- A clear `Leagues` / `Leaderboard` title.
- A refresh button positioned at the top of the leaderboard.
- A clear visual separation between the header and leaderboard content.

Keep the layout clean and suitable for a mobile portrait screen.

### B. Leaderboard list

Create a vertically scrollable leaderboard with exactly 10 fake players.

Each row must display:

- Player rank.
- Player name.
- Player points.

Requirements:

- The rows must be sorted by points, highest first.
- Ranks must match the displayed order.
- One mock player must represent the currently logged-in player.
- The current player's row must have a clearly different background/theme.
- The current player should also have a small `YOU` indicator or equivalent so the distinction is not communicated through color alone.
- The UI must handle different player-name lengths without breaking the layout.
- Use a reusable row component/prefab where appropriate.

Use fictional names and reasonable fake point values. Do not introduce real player identities or real reward calculations.

### C. Leaderboard states

The leaderboard must support these states:

**Loading**
- Display a loading indicator or clear loading text.
- Prevent confusing interactions while loading.
- Do not leave old content in a misleading state.

**Success**
- Display the 10 mock players.
- Show their ranks, names, and points.

**Empty**
- Display an appropriate empty-state message.
- Do not show stale leaderboard rows.

**Error**
- Display a readable error message.
- Provide a way to retry using the refresh button.
- Do not show a fake success result when the operation has failed.

Do not rely on the existence of backend calls to implement these states.

### D. Refresh button

Place a refresh button at the top of the leaderboard.

For now, it must use the mock data provider to demonstrate the UI states.

Use a predictable sequence, for example:

`Success → Loading → Empty → Loading → Error → Loading → Success`

Requirements:

- Every refresh initiates a Loading state.
- After Loading, transition to the next state in the mock sequence.
- The sequence must be deterministic and easy to test.
- Provide a reasonable, configurable delay so the Loading state can actually be seen.
- Prevent repeated clicks from starting overlapping refresh operations.
- The refresh button must work again after Loading finishes.
- Error and Empty states must be recoverable by refreshing.

Do not create random results that make testing difficult.

### E. Finish Match button

At the **bottom of the screen**, add a button with this exact label:

`Finish Match`

Place the text `Finish Match` on top of the button if it is implemented as a separate label; otherwise, the button itself must display that text.

Its purpose is to provide a testing entry point for the future match-result reporting flow.

For this stage:

- It must only trigger a local mock interaction.
- It must not contact a backend.
- It must not award actual coins or implement ranking/reward calculations.
- It must not invent or assume the actual match scoring rules.
- Display a small status message near the button indicating what happened.

Make it clear that the interaction is a simulation and that no real request was sent.

### F. Match-report/synchronization status

Reserve a small area near the Finish Match button for a future submission/synchronization status.

For the mock implementation, it can display states such as:

- `No mock report submitted`
- `Mock result pending`
- `Mock result submitted`
- `Mock submission failed`

These are presentation/demo states only. Do not implement a persistent request queue or retry mechanism.

Do not display a full failed-request queue to normal players.

## 4. Unity UI implementation requirements

Use uGUI components.

Recommended structure:

- Canvas.
- CanvasScaler.
- GraphicRaycaster.
- Header.
- Refresh button.
- Leaderboard ScrollRect.
- Viewport and Content.
- Reusable leaderboard row.
- Loading state view.
- Empty state view.
- Error state view.
- Bottom Finish Match area.
- Match-report status text.

Use appropriate Unity layout components where they make sense:

- VerticalLayoutGroup.
- HorizontalLayoutGroup.
- ContentSizeFitter, where appropriate.
- LayoutElement.
- ScrollRect.
- Mask or RectMask2D.

Avoid conflicting layout systems or unnecessary nested layout components.

### Responsive layout

The UI should work on a mobile portrait aspect ratio.

Account for:

- Canvas scaling.
- Safe areas/notches.
- Different screen heights.
- Scrollable content.
- Readable font sizes.
- Reasonable button sizes and spacing.

Do not hardcode screen positions in a way that breaks when the resolution changes.

Use existing fonts and assets when possible. Do not spend time creating decorative art, animations, or unnecessary visual effects.

## 5. Architecture and assembly requirements

All Leagues-related code must live in its own assembly or a small set of dedicated assemblies.

The goal is to keep the feature isolated and make its non-UI logic testable without entering Play Mode.

Use a simple, one-directional dependency structure.

Suggested separation:

- **Leagues Core:** Pure C# models, state definitions, and application-level logic/contracts. No `UnityEngine` dependencies.
- **Leagues UI/Unity:** MonoBehaviours, uGUI components, and presentation logic.
- **Leagues Mock:** Optional separate assembly for the mock data provider, if justified.

You do not need to create all three assemblies if two provide sufficient separation.

Rules:

- Avoid circular assembly dependencies.
- Do not reference unrelated game assemblies unless necessary.
- Keep domain/data logic independent of uGUI.
- Keep `MonoBehaviour` scripts focused on Unity-facing responsibilities.
- Avoid putting all feature logic into one large UI controller.
- Use interfaces or small contracts where they provide a real separation benefit.
- Avoid unnecessary abstractions and dependency-injection frameworks.

Do not create a large architecture for a single screen.

The UI should consume data/state through a clearly defined boundary rather than owning all leaderboard logic itself.

## 6. Future API integration — PLAN ONLY, DO NOT IMPLEMENT

I want the architecture to accommodate a future API client, but **do not start implementing the API client or connecting to any backend during this task**.

Record a concise implementation plan for this future work and present it to me for review.

The intended future behavior is:

### One API client

There should be one clear API client/boundary responsible for Leagues API communication.

It will eventually need to:

- Send requests.
- Inspect transport and HTTP failures.
- Parse and validate the response body.
- Check the application's response envelope and business-level status.
- Distinguish a successful response from a request that returned HTTP 200 but contains a business failure.
- Return a clear result to the application/UI layer.

The UI should eventually:

- Display the failure result if a request fails.
- Display the updated leaderboard after a successful response.
- Disable or hide Leagues appropriately if the remote feature flag indicates that Leagues is disabled.

Do not implement these behaviors against a real or fake HTTP endpoint now.

### App version on requests

Every future client request must include the current application version.

Plan one consistent way to supply this information to the future API client. Do not scatter version-handling code across individual UI components.

Do not implement request headers, HTTP code, or app-version transmission now.

### Future match reporting

The future client should report a match-result claim to the backend, not calculate authoritative points or grant coins locally.

Keep this distinction in mind when defining the UI boundary. Do not invent scoring or reward rules.

**Important:** Planning and documenting these responsibilities is allowed. Implementing the API client, backend integration, remote configuration requests, or actual match-report submission is not.

## 7. Mock data requirements

Use exactly 10 fake leaderboard entries.

The mock dataset must include:

- Stable player identifiers.
- Player names.
- Point values.
- A clear indication of which entry belongs to the current player.

Keep the data in one place.

Do not duplicate the dataset across UI scripts.

The mock provider should be replaceable later without requiring a rewrite of the UI.

Do not implement permanent storage or a real player identity system.

## 8. Testing requirements

The non-UI logic should be testable through Unity EditMode tests without entering Play Mode.

At minimum, verify:

- Mock leaderboard contains exactly 10 entries in its populated state.
- Sorting is correct.
- Rank assignment is correct.
- Current-player identification works.
- State transitions work.
- Refresh cannot create overlapping operations.
- Empty and Error states do not retain stale visible leaderboard rows.
- Mock Finish Match interaction produces the expected local status.
- The Core assembly has no dependency on `UnityEngine`.

Do not claim UI visual tests passed merely because the scripts compile.

## 9. Out of scope

Do not implement:

- Backend communication.
- HTTP/API client.
- Authentication.
- Remote configuration requests.
- App-version request headers.
- Real match-result reporting.
- Persistent queues or retry logic.
- Coin rewards.
- Promotion/relegation.
- League assignment or settlement.
- Real scoring rules.
- Global leaderboard logic.
- Networking or multiplayer logic.
- Production-ready anti-cheat.
- Unnecessary settings screens or extra menus.

These can be addressed in later tasks.

## 10. Final report

When the task is complete, provide:

1. Final UI hierarchy.
2. Final folder and assembly structure.
3. Description of each important script and its responsibility.
4. Explanation of the assembly dependency direction.
5. Mock dataset structure and refresh-state sequence.
6. How to test the UI and its different states.
7. EditMode tests executed and their actual results.
8. Any known issues or unfinished work.
9. The proposed future API-client integration plan, clearly marked as **not implemented**.

Keep the implementation focused on this UI vertical slice. Prefer a small, clean, testable solution over unnecessary architecture or features.
| 
| 
| 
Starting Stage 0 (inspection only, no modifications). Reading the index and project layout first.

The repo root has no Unity project; it's likely under `slice`. Checking there, along with the mandatory Unity-client docs.

The Unity Editor is running, so I'll query it read-only: open scene, hierarchy, Canvas/EventSystem, TMP availability, and console state. Nothing will be created or modified.

My inspection script had compile errors of my own making (wrong namespaces). Fixing and re-running — still read-only.

The Editor inspection succeeded (after three of my own script compile errors, which created nothing). One last read-only check on input handling and version control before I report.

# Stage 0 report — inspection only

Nothing was created, modified, or deleted. The scene `SampleScene` is not dirty, and the Editor was not in Play mode at any point.

## What I found

| Item | Finding |
|---|---|
| Unity version | `6000.3.8f1` (matches the README pin) |
| Unity project location | `slice/unity` (the repo root is not a Unity project) |
| Scenes | One scene only: `Assets/Scenes/SampleScene.unity`, the only entry in Build Settings |
| Scene contents | `Main Camera` (with `UniversalAdditionalCameraData`), `Directional Light`, `Global Volume` — the stock URP template |
| Canvas / EventSystem | None. No Canvas, no GraphicRaycaster, no EventSystem in the scene |
| uGUI | Available (`com.unity.ugui 2.0.0`, assembly `UnityEngine.UI`) |
| TextMeshPro | Available (`Unity.TextMeshPro`, part of uGUI) |
| TMP font assets | None in the project; TMP's default (LiberationSans) will be created on first use |
| Project sprites, UI prefabs, UI fonts | None |
| Assembly definitions | None in `Assets/` |
| Existing C# | Only the template's `Assets/TutorialInfo/Scripts/Readme.cs` and its editor script |
| Leagues code to reuse | None |
| Naming / UI style conventions | None exist yet |
| Input handling | New Input System only (`activeInputHandler: 1`) |
| Render pipeline | URP with mobile and PC render-pipeline assets; Linear colour space |
| Test framework | `com.unity.test-framework 1.6.0` installed |
| Console | 0 errors; 1 unrelated warning from the AI Assistant package about account access |

## Discrepancies you should know about

1. **The README and `docs/engineering/unity-client.md` describe work that does not exist.** The README's "Try the screen" section describes a League scene showing 50 rows, and the conventions doc lists six `Hexabout.Leagues.*` assemblies. In reality the Unity project is an untouched template. There is no conflict for this task, because your scope explicitly excludes that work, but the README is currently inaccurate.
2. **The folder is not a Git repository**, even though AGENTS.md lists Git and asks for diff inspection. I cannot show a Git diff or make commits until one is initialised. I will not run `git init` without your say-so.
3. **EventSystem input module:** because the project is set to the new Input System only, the EventSystem needs `InputSystemUIInputModule`, not the default `StandaloneInputModule`. I will add it that way.

## Proposed plan

**Stage 1 – design.** I will present the full hierarchy tree, assembly layout, mock data shape, refresh state machine, and the file list for approval before any implementation. This is covered in the Stage 1 report below.

**Stage 2 – structure.** Create the assembly definitions, the row prefab, and the Canvas hierarchy under a new `LeaguesScreen` object in `SampleScene`, built through Unity MCP.

**Stage 3 – behaviour.** Add the mock provider, the refresh presenter, and the Finish Match simulation.

**Stage 4 – verification.** Run EditMode tests and do a Play Mode visual pass, which I will announce before entering.

## Stage 1 proposal — awaiting your approval

### Hierarchy

```
SampleScene
└─ LeaguesScreen                      Canvas + CanvasScaler + GraphicRaycaster
   └─ SafeArea                        RectTransform (safe-area insets applied by script)
      ├─ Header                       Image (divider bar) + HorizontalLayoutGroup
      │  ├─ Title                     TextMeshProUGUI "Leaderboard"
      │  └─ RefreshButton             Button + Image + TMP label "Refresh"
      ├─ BoardArea                    (stretch-fill) – holds the state views, one active at a time
      │  ├─ LeaderboardList           ScrollRect (vertical) + RectMask2D
      │  │  └─ Viewport
      │  │     └─ Content             VerticalLayoutGroup + ContentSizeFitter
      │  │        └─ Row × 10         instances of LeaderboardRow prefab
      │  ├─ LoadingView               TMP "Loading leaderboard…"
      │  ├─ EmptyView                 TMP "No players on this board yet"
      │  └─ ErrorView                 TMP "Couldn't load the leaderboard. Tap Refresh to retry."
      └─ Footer                       VerticalLayoutGroup, pinned to the bottom
         ├─ ReportStatusText          TMP (the four mock status strings)
         ├─ FinishMatchButton         Button + Image + TMP label "Finish Match"
         └─ SimulationNote            TMP "Simulation only — no request is sent"

EventSystem                           EventSystem + InputSystemUIInputModule
```

- **Canvas scaling:** reference resolution 1080×1920, scale-with-screen-size, match on height. All positioning uses anchors and layout groups, with no hard-coded screen coordinates.
- **Row prefab:** a horizontal layout of rank, name and points, with a `YOU` tag. The name column has a fixed width and truncation, so long names cannot push points off-screen.
- **Current-player row:** highlighted with both a different background and the visible `YOU` tag.
- **State views:** the four board views are mutually exclusive. Loading, Empty and Error deactivate the list, so stale rows are never visible.
- **Design choice:** the title reads "Leaderboard" rather than "Leagues". The task allows either, and the docs list no approved wireframe to follow.

### Assemblies and dependency direction

```
Hexabout.Leagues.Core   (no references, no UnityEngine)
        ▲
Hexabout.Leagues.Presentation  (references Core, UnityEngine.UI, Unity.TextMeshPro)

Hexabout.Leagues.Mock   (references Core)      ← replaceable later by a real provider
        ▲
Hexabout.Leagues.Composition (references Presentation, Mock, Core)  ← wires the screen to the mock provider

Hexabout.Leagues.Tests   (references Core, Mock, Presentation; EditMode only)
```

The existing convention doc names `Domain`, `Application`, `Infrastructure`, `Presentation` and `Composition`. I am proposing a smaller set because this task has no networking or queue. I would introduce the real `ILeagueApi` port in `Application` later rather than create empty assemblies now. This needs your sign-off, since it deviates from `unity-client.md` §3.

| Assembly | Holds |
|---|---|
| `Core` | `LeaderboardEntry` (id, name, points, `IsCurrentPlayer`), `LeaderboardState` (Loading / Success / Empty / Error), `LeaderboardPresenter` (owns state, the refresh sequence, and the "one refresh at a time" rule), `ILeaderboardProvider`, `MockReportStatus` and the mock Finish Match state |
| `Presentation` | `LeaderboardRow` (fills one row), `LeaderboardListView` (creates and recycles rows), `LeaderboardScreen` (one small binder: state in, view out) |
| `Mock` | `MockLeaderboardProvider` (the single copy of the 10-entry dataset, and the scripted Success → Empty → Error → … outcomes) and `MockMatchReporter` |
| `Composition` | `LeaguesBootstrapper` (creates the presenter with the mock provider and hands it to the screen) |

### Mock data and refresh behaviour

- **Dataset:** 10 entries in one place in `MockLeaderboardProvider`, with stable IDs (`p-01`…`p-10`), fictional names, and `p-07` as the current player. Core sorts by points (highest first, then ID for ties) and assigns ranks 1–10.
- **Refresh sequence:** initial load gives Success. Each refresh always goes to Loading first, then advances through Empty → Error → Success → Empty → …. This differs from the sequence in your task, which alternates Loading with results; mine matches it in spirit but makes every click show one new state.
- **Delay:** a configurable value, default 1.5 seconds, supplied through an injected delay so tests never wait in real time.
- **Overlapping clicks:** the presenter rejects a refresh while one is in flight, and the button is non-interactable during Loading.
- **Finish Match:** cycles `No mock report submitted` → `Mock result pending` → `Mock result submitted` → `Mock submission failed`. It touches nothing in Core except this status enum, and changes no points.

### Files to create

All under `slice/unity/Assets/`:

- `_Leagues/Scripts/Core/`, `/Presentation/`, `/Mock/`, `/Composition/`, each with its `.asmdef`
- `_Leagues/Prefabs/LeaderboardRow.prefab`
- `_Leagues/Tests/` with its `.asmdef` and NUnit test files

Modified: `Assets/Scenes/SampleScene.unity` (adds `LeaguesScreen` and `EventSystem`). TMP will also generate its Essentials folder on first use; this is unavoidable when using TextMeshPro.

### Future API integration — plan only, not implemented

1. **One API client** in an `Infrastructure` assembly. It implements an `ILeaderboardProvider` port defined in a non-UI assembly. It sends the request, classifies transport and HTTP failures, parses and validates the body shape, then checks the envelope `status`. HTTP 200 with `status:"fail"` is returned as a failure. The result is a typed success or error, and the presenter maps it to the existing states, so the screen needs no change.
2. **App version:** one `IAppVersion` source in Composition, passed into the client's constructor. The client attaches `X-App-Version` to every request. No UI component handles versioning.
3. **Match reporting:** the Finish Match button calls a `SubmitMatchResult(matchId, claim)` port. The request carries a claim only, never points or coins. The client shows the returned state (`provisional`, `confirmed`, and so on) in the reserved status area.
4. **Feature flag:** a `LeaguesEnabled` value from the config endpoint, consumed by Composition to hide `LeaguesScreen` when false.

## Questions for you

1. Do you approve the hierarchy and layout as proposed?
2. Do you accept the four-assembly layout (Core / Presentation / Mock / Composition) in place of the convention doc's six, or do you want the empty `Application` and `Infrastructure` assemblies created now to match the doc?
3. Is the refresh sequence I described (one click shows Loading, then the next result in turn) what you want, or do you want the literal Success → Loading → Empty → … alternation from the task?
4. Should I initialise Git in `slice` or at the repo root so that diffs and commits are possible, or will you handle version control?

I will wait for your approval before starting Stage 2.
|
|
|
write the design down on a unity-client-UI.md (and extra files if needed) inside [engineering](./docs/engineering/) , also don't change [unity-client.md](./docs/engineering/unity-client.md) for yourself, you are responsible for the UI only on this task
answers to questions:
1. approved
2. explain them to me and pro/con each of them so i decide
3. at the start the list should refresh once (on 'Loading' state) then show the list ('Success' state), then if  you press the refresh button, the state goes to 'Loading' and after loading the data (right now its the mock data) update to the next state, which for the purpose of testing, the first refresh should show 'Error' state then on the second refresh, after 'loading' state, it shows the 'success' state and the rotation happens like this (again this is for testing right now, it'll be updated with the backend response later on when asked you to do it myself)
4. i added git at the repo root myself, ask me for each step if you want to commit anything and explain why in short for me
____________________________

| 3 | (writing  details for Sonnet5.6 to Give me a detailed prompt for report result Queue on Unity side)
| 
| 
| 
i want to have a queue (each entry with playerID that is logged in and the report of the match result) which the unity client should try to send it  after 'retryWaitTime' seconds after even if it fails. also:

* The body of the result report is yours to design. What the phone sends, and what the server believes, is part of the task. You may change the rest of the contract too; write down why.
* The stub can be told to misbehave, so you can show your client coping: answer slowly, answer HTTP 500, answer HTTP 200 with "status": "fail", and accept a report but lose the answer.
* The stub prints every request it receives (path, body) and the results it has counted, so the behavior can be checked from its output.
* EditMode tests (Unity Test Framework, NUnit) where the logic is.
* a retry reuses the same report
* a report whose answer was lost is counted once
* the queue, loaded again after a "restart", sends once
* logout cancels the work and a late answer is ignored
* a fail with HTTP 200 is not shown as success
* a report the server refuses for good is not retried forever
* a README_ConnectionTest.md with the Unity version, how to start the stub and switch its modes, how to try the screen, and one command that runs the tests from the command line (Unity batch mode)
| 
| 
| 
Here's the agent prompt. I used `retryWaitTime` as a per-entry value that grows with each failure, following D20, and put the player ID in the queue entry but not in the request body.

```text
Task: implement the match report queue behind the Finish Match button, and its tests. Reuse the existing UI and stub.

Read only: api-contract.md, unity-client.md, CHOICES.md, reporting/UI scripts, asmdefs, stub endpoints.

QUEUE ENTRY (persisted per D18, atomic write)
reportId, ownerPlayerId (logged-in user), matchId, opponentId, outcome, finishedAt, attempts, retryWaitTime

CONTRACT
POST /v1/matches/{matchId}/result
Headers: X-Player-Id, X-App-Version, X-Platform
Body: {"reportId","opponentId","outcome":"win|loss","finishedAt"}

Success: {"status":"success","data":{"state":"provisional|confirmed","totalPoints":n,"duplicate":bool}}
Failure: {"status":"fail","error":{"code":"...","retryable":bool},"message":"..."}

Server trust:
- Identity comes from X-Player-Id (stands in for a real auth token), never the body.
- outcome and opponentId are claims; finishedAt is informational.
- The server calculates points. The client sends none.
- Dedup key: (matchId, playerId). Same claim again: success, duplicate=true, not recounted. Different outcome: permanent fail.

QUEUE RULES
1. Save before the first send. One entry per (matchId, owner). One send loop.
2. Send only the logged-in user's entries.
3. Retryable failure: attempts++, retryWaitTime = min(2 × 2^(attempts-1), 300) s, then wait a random 50-100% of it.
4. A waiting entry must not block other due entries.
5. Retry reuses reportId, matchId and body unchanged.
6. Success or duplicate: remove. retryable=false: remove and log.
7. Timeout, network error, 408, 429 (honour Retry-After), 5xx, unreadable response: retry. 401: pause. Other 4xx: permanent.
8. After restart, send each pending entry once, then resume backoff.
9. Logout cancels the send, keeps the entry, adds no attempt. Ignore late responses from an old session.
10. HTTP 200 with status=fail is never shown as success.

STUB
Align it with this contract. Modes, switchable while running: normal, slow (longer than client timeout), http500, status-fail (retryable and permanent), lost-response (count, then drop).
Print every request (path, body) and every counted result.

TESTS (EditMode, NUnit; fake transport, clock, storage)
- retry reuses the same report
- lost answer is counted once (fake server that dedups)
- reloaded queue sends once
- logout cancels and late answer is ignored
- 200 with fail is not success
- permanent refusal is not retried
- user B never sends user A's entry
Add a stub test for dedup.

DOCS
- api-contract.md: update, with one line of reasoning per change.
- README_ConnectionTest.md: exact Unity version (from ProjectVersion.txt), start the stub, switch modes, try the screen, and one test command:
  Unity -batchmode -projectPath <path> -runTests -testPlatform EditMode -testResults results.xml -logFile -
  (no -quit; give the real Unity executable path for my OS)
- Link it from README.md.

Run the tests and the command. Report files changed, real results and anything unverified.
```

One limit to record in your design notes: `X-Player-Id` can be faked by anyone. That's acceptable for a stub, but production has to get the player's identity from a verified token. 
| 
| 
|
Accepted
__________________
