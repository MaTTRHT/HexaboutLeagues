# Hexabout Leagues — vertical slice

A thin vertical slice of the weekly League feature for the fictional 1v1 game Hexabout: a Unity 6 client (leaderboard + resilient match reporting) and a small backend stub that can misbehave on purpose.

## Unity version
Unity **6000.3 LTS** — exact patch pinned here after the project is first created/opened: `6000.3.8f1`. Unity Personal is sufficient.

## Repository layout
- `slice/unity/` — Unity project (Leagues assemblies, EditMode tests)
- `slice/backend/` — backend stub (.NET 10 minimal API, no third-party packages)
- `PRD.md` / `DESIGN.md` / `CAPACITY.md` / `OPS.md` / `PERF.md` — hiring deliverables
- `docs/` — contract, conventions, ADRs (start at `docs/INDEX.md`)

## Run the backend stub
Requires the .NET SDK pinned in `slice/backend/global.json` (.NET 10).

```
cd slice/backend
dotnet run -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false
```
The stub listens on **http://127.0.0.1:5080**. It seeds 50 fake players and prints every request (method, path, app version, mode) and every counted result with the player's new total. Full details: [slice/backend/README.md](slice/backend/README.md).

### Failure modes
Switchable at runtime, per endpoint, without restarting (restart would wipe state):
| Mode | Behavior |
|---|---|
| `normal` | immediate success |
| `slow` | delays the response (simulates bad network) |
| `http500` | responds HTTP 500 |
| `status-fail` | HTTP 200 with `"status": "fail"` |
| `lost-response` | records the result, then drops the connection before answering |

## Try the screen
1. Open `slice/unity` in Unity, let it import (first open generates `.meta` files).
2. Play mode → the League scene shows the leaderboard (loading → 50 rows), a **Finish match** test button that stands in for gameplay, and refresh.
3. Point the client at the stub (localhost, default in `Composition`). Toggle failure modes in the stub and watch the client retry, queue, survive restart (Play mode restart), and ignore late responses.
4. The `leaguesEnabled` remote-config flag hides the Leagues entry when off.

## Run the tests (one command each)
Unity EditMode tests (batch mode — adjust the editor path to yours):
```
"C:\Program Files\Unity\Hub\Editor\<version>\Editor\Unity.exe" -batchmode -projectPath slice/unity -runTests -testPlatform EditMode -testResults slice/unity/test-results.xml -logFile slice/unity/test-log.txt
```
Backend stub tests:
```
dotnet test slice/backend
```

## Documentation
`docs/INDEX.md` is the entry point — it routes every task to the minimum set of documents. `docs/decisions/CHOICES.md` holds the decision log (D1–D24); ADRs live in `docs/decisions/`.

## Notes
- The stub uses fake identities and simulated verification; it demonstrates client robustness, not production anti-cheat.
