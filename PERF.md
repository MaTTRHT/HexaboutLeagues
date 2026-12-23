# PERF — Hexabout Leagues

## Environment
- Machine: (to fill — model, CPU, RAM)
- Target: Unity Editor, ___, development build? (to fill)

## Budget for a cheap phone
| Metric | Budget |
|---|---|
| Frame time on leaderboard screen | ≤ 16 ms (60 fps) |
| Allocations per frame at rest | ≤ 1 KB, zero steady growth |
| Memory added by Leagues | ≤ 30 MB |
| Build size added by Leagues | ≤ 2 MB |

## Scenarios measured
1. Open leaderboard (cold) 2. Manual refresh 3. Screen at rest (idle 10 s)

## Before (first measurement)
| Scenario | Worst frame (ms) | Alloc/frame at rest | Alloc/frame on refresh | Memory |
|---|---|---|---|---|
| open | _ | _ | _ | _ |
| refresh | _ | _ | _ | _ |
| at rest | _ | _ | _ | _ |

## First problem found
_(to fill after profiling)_

## Fix
_(to fill)_

## After
| Scenario | Worst frame | Alloc/frame | Memory |
|---|---|---|---|
| open | _ | _ | _ |
| refresh | _ | _ | _ |
| at rest | _ | _ | _ |

## Evidence
_(screenshots / exported Profiler data in ai/evidence/ — links to fill)_

## Limitations
_(to fill: what Editor numbers do not tell you about a real cheap phone — thermal throttling, fill rate, GC pauses on mobile Mono/IL2CPP, touch latency, real network variance)_

*Numbers must come from real reproducible runs; nothing here is estimated.*
