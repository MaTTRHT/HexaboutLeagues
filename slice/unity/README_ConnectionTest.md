# Connection test — Unity client ↔ backend stub

How to run the local backend stub and check that the Leagues screen talks to it. This is a manual connection test, not a substitute for the automated tests.

## Prerequisites

- Unity **6000.3.8f1** exactly (see `slice/unity/ProjectSettings/ProjectVersion.txt`).
- .NET SDK 10 (pinned in `slice/backend/global.json`): check with `dotnet --version`.
- Nothing else. The stub has no third-party packages; the client uses only Unity's own networking.

## 1. Start the backend stub

```
cd slice/backend
dotnet run -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false
```

The two `-p:` flags are required with this git configuration: the build fails without them because SourceLink rejects the repo's commit hash. This is a build workaround, not a stub change.

Expected startup line: `listening: http://127.0.0.1:5080`. The stub seeds one league (`L-0001`) with 49 bots; any new `X-Player-Id` joins that league until it has 50 rows. State is in memory only — restarting wipes it.

Quick check that it is up:

```
curl http://127.0.0.1:5080/v1/config -H "X-Player-Id: p-dev" -H "X-App-Version: 0.1.0"
```

## 2. Start the Unity client

1. Open `slice/unity` in Unity 6000.3.8f1 and wait for the script compile to finish.
2. Open `Scenes/SampleScene.unity` and press Play.

The scene's `LeaguesBootstrapper` defaults to `http://127.0.0.1:5080`, player id `p-dev` and empty app version (= the build version). All three are serialized fields on the component if you need to change them.

What you should see:

- **Leaderboard fills with rows** — the GET `/v1/leagues/me/leaderboard` request worked; your row (`p-dev`, rank 50, 0 points) carries the `YOU` tag.
- **Flag off** — edit the stub is not needed for this: the flag comes from `/v1/config`; if the config request fails and no value was cached before, the Error view says "Leagues are unavailable right now." A previously successful fetch is cached in `PlayerPrefs` (per app version) and is used when a later fetch fails.
- **Stop the stub and press Refresh** — the Error view appears; start the stub again and Refresh recovers.
- **Finish Match** — shows "You won/lost. Report queued." then, once the server answers, "Report recorded (weekly total N pts)." A win gives +3 (server-side). Every request and every counted result is printed in the stub's console window. The report queue file is at `%USERPROFILE%/AppData/LocalLow/<company>/<product>/leagues/reports.json`.

## 3. Switch failure modes (no restart needed)

Per endpoint, while the stub is running:

```
POST http://127.0.0.1:5080/_modes/{config|leaderboard|result}/{normal|slow|http500|status-fail|lost-response}[?seconds=N]
```

Examples:

```
curl -X POST "http://127.0.0.1:5080/_modes/leaderboard/slow?seconds=12"   # client times out at 10 s -> Error view
curl -X POST "http://127.0.0.1:5080/_modes/leaderboard/http500"           # Error view; Refresh recovers
curl -X POST "http://127.0.0.1:5080/_modes/leaderboard/status-fail"       # HTTP 200 + status fail -> Error view, never success
curl -X POST "http://127.0.0.1:5080/_modes/result/lost-response"          # report recorded, answer dropped -> client retries, +3 counted once
curl -X POST "http://127.0.0.1:5080/_modes/result/normal"                 # back to normal
```

`GET http://127.0.0.1:5080/_modes` lists the current modes. Control endpoints are never failure-injected.

Two stub quirks to expect:

- `slow` defaults to 10 s, which is exactly the client's timeout, so a plain `slow` also produces a timeout.
- The stub has no `X-Platform` handling and ignores unknown body fields; it deduplicates reports by `(matchId, playerId)` — a repeated report returns `alreadyRecorded` and recounts nothing.

## 4. Run the automated tests

EditMode tests live in `Assets/_Leagues/Tests` (assembly `Hexabout.Leagues.Tests`). Run them from the editor: **Window → General → Test Runner → EditMode tab → Run All** (do not enter Play mode).

One command, from `slice/unity`, if you prefer the CLI (adjust the Unity path if needed):

```
"C:/Program Files/Unity/Hub/Editor/6000.3.8f1/Editor/Unity.exe" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults Temp/editmode-results.xml -logFile Temp/editmode-test.log ; findstr /C:"passed" Temp/editmode-results.xml
```

The stub's own tests are separate and do not need Unity:

```
cd slice/backend
dotnet test tests -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false
```

## Current state of this document's subject

- Implemented and committed: the report queue (steps 1–5, including the settle/pop fix) and the doc updates (step 7). Linked from `docs/engineering/testing.md`.
- Still pending: the EditMode queue tests (step 6, test matrix in `docs/engineering/testing.md` §3); run them via Test Runner or the command above once written.
