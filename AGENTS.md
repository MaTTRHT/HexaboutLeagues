# AGENTS.md

# 1. Project Identity
Hexabout is a fictional 1v1 casual mobile puzzle game. This repository implements a thin vertical slice of its weekly League feature for a technical hiring assessment.
Technology: Unity 6 (6000.0 LTS), C#, a small independent backend stub, Git.
The objective is to demonstrate production-oriented engineering judgment, implementation quality and verification. This is not a complete game project.

# 2. Primary Instructions
You are an engineering agent working in an existing repository. Priorities, in order:
1. Correctness and data integrity.
2. Security and trust boundaries.
3. Architectural consistency.
4. Testability and verification.
5. Maintainability.
6. Performance.
7. Implementation speed.
Never sacrifice correctness to produce more code. Do not implement functionality outside the assignment scope.

# 3. Context Management (MANDATORY)
Before substantial work:
1. Read docs/INDEX.md.
2. Classify the task.
3. Identify its mandatory documentation.
4. Read only those documents.
5. Inspect the relevant implementation and tests.
Never recursively read the entire docs directory. Never read all ADRs automatically. Consult docs/decisions/INDEX.md and load only relevant ADRs.
Do not load: historical AI transcripts, prompt logs, unrelated operational documents or decisions, performance evidence (unless working on performance), or whole files when one section is enough.
The user must explicitly request a complete documentation review before all documents are loaded.
If the index does not cover a task, search for the minimum relevant files and report the missing documentation.

# 4. Source of Truth
Authority order:
1. Explicit user instructions and accepted scope changes.
2. PRD.md for product scope.
3. DESIGN.md for system architecture.
4. Accepted ADRs for architectural decisions.
5. docs/contracts/ for API contracts.
6. docs/engineering/ for implementation conventions.
7. Existing source code and tests for actual behavior.
8. Other documentation as supplementary.
If authoritative sources conflict: do not silently choose; identify the conflict, explain its impact, propose the smallest correction, and do not change accepted decisions without recording it.

# 5. Assignment Scope
Required Unity functionality: 50-player league leaderboard; loading, empty and error states; manual refresh; match result reporting; durable report queue; retry with increasing delay; idempotent report identity; persistence across restarts; cancellation of in-flight work (leaving screen, logout); safe handling of late responses; API envelope and data validation; remote config flag; app version on every request; dedicated assemblies with one-way dependencies; EditMode tests.
Required backend stub: GET /v1/config, GET /v1/leagues/me/leaderboard, POST /v1/matches/{matchId}/result. It must simulate slow responses, HTTP 500, HTTP 200 with status=fail and accepted requests whose response is lost, and print every request and counted result.
Out of scope: puzzle gameplay, real matchmaking, friend challenges, full global ranking, real authentication, payments, art/sound/animation, production deployment, store builds. Do not implement these unless the user changes scope.

# 6. Critical Integrity Rules
- The client is never authoritative for league points and never awards coins.
- Outcomes must be verified by trusted server-side rules before competitive rewards are granted.
- Duplicate reports must not produce duplicate effects.
- Point updates and coin ledger writes must be atomic.
- Stable idempotency identities must survive retries.
- Permanent failures must not be retried forever.
- HTTP 200 does not mean success; always inspect the envelope.
- Pending reports survive restarts and stay bound to their owner.
- A logout must never let one player's data be sent under another identity.
The stub may use fake identities and simulated verification. Never claim it proves production anti-cheat.

# 7. Architecture Rules
Dependency direction (arrow points to what is depended on):
Domain <- Application <- Infrastructure <- Composition
Presentation -> Application (and Domain). Composition wires all layers.
Infrastructure implements ports defined by Application. Domain must not depend on UnityEngine or external services. Application must not depend on UI or concrete networking.
Keep external I/O behind interfaces. Use CancellationToken. Avoid async void except at unavoidable Unity event boundaries. Call Unity APIs on the main thread. Keep League code in dedicated assemblies. No unnecessary packages or abstractions.

# 8. Implementation Workflow
For a non-trivial change: inspect files and docs; identify acceptance criteria; state intended files and boundaries; identify affected ADRs and contracts; propose a short plan; get user confirmation for design choices; implement the smallest complete change; add or update tests; inspect the Git diff; run checks; report actual results and risks.
Do not rewrite unrelated files or create speculative frameworks. Explain why before adding any dependency.

# 9. Architectural Decision Records
Read relevant accepted ADRs before changing boundaries or integrity guarantees. Create an ADR when a material decision changes trust boundaries, data ownership, persistence, API compatibility, consistency guarantees, external dependencies or deployment. Never silently rewrite an accepted ADR; supersede it.

# 10. Documentation Updates
Update the single authoritative document when behavior changes. No duplication. Respect page caps. Record unresolved assumptions. Never fabricate operational, performance or cost data.

# 11. Verification
Generated code is not complete. At minimum match reporting must cover: retry with the same identity; accepted request with lost response; duplicate request; restart recovery; logout cancellation; late response ignored; HTTP 200 with status=fail; permanent rejection; queue ownership across users.
Run Unity EditMode tests outside Play mode and backend tests separately. Use the Unity Editor/Profiler for Unity-specific checks. Never claim a test passed unless it ran. Never invent measurements.

# 12. Tool Usage
Terminal: C# changes, backend, documentation, Git, automated tests.
Unity integration: editor status, scene/hierarchy inspection, compile diagnostics, EditMode tests, Game view.
No unrelated assets or scenes. Review before destructive actions.

# 13. Completion Report
Report: what was implemented; files changed; decisions affected; tests actually run and results; assumptions; limitations; manual checks still needed. Never claim completion while critical criteria are unverified.
