# Documentation Index
Entry point for project knowledge.

## Retrieval policy
Do not read the whole documentation directory. For each task: identify its category; read mandatory references; load conditional ones only if needed; consult the ADR index; inspect the code and tests. Prefer section reading or exact search. Do not load transcripts, prompt logs or evidence unless working on the AI reporting deliverable.

## 1. Product requirements
Canonical: PRD.md. Use for MVP scope, Must/Should/Won't, user flows, assumptions, milestones, cut line. Load when changing behavior or judging scope.

## 2. System architecture
Canonical: DESIGN.md. Use for components, data ownership, data model, API list, security, idempotency, caching, jobs, scale, compatibility. ADRs are listed in docs/decisions/INDEX.md; load only relevant ones.

## 3. API and backend
Mandatory: docs/contracts/api-contract.md. Additional: DESIGN.md. Decisions: ADR-0001, 0002, 0004. Covers endpoints, contracts, error envelopes, idempotency, versioning. Do not infer behavior from endpoint names.

## 4. Unity client
Mandatory: docs/engineering/unity-client.md. Additional: PRD.md, relevant DESIGN.md sections. Decisions: ADR-0003, 0004. Covers assemblies, dependencies, lifecycle, async, cancellation, UI state, persistent queue.
For the Leagues screen UI (uGUI, mock only): docs/engineering/unity-client-UI.md.

## 5. Match reporting and integrity
Mandatory: docs/contracts/api-contract.md, docs/engineering/unity-client.md. Decisions: ADR-0001, 0002, 0003. Also: reporting code, queue persistence, its tests. Skip leaderboard and operations material.

## 6. Leaderboard
Mandatory: PRD.md (leaderboard), api-contract.md, unity-client.md. Additional: DESIGN.md (data model, caching). Decisions: ADR-0004; ADR-0005 if changing week boundaries.

## 7. Weekly settlement
Mandatory: PRD.md, DESIGN.md (data model, jobs), api-contract.md. Decision: ADR-0005. Also: settlement code, idempotency and coin ledger tests.

## 8. Testing and debugging
Mandatory: docs/engineering/testing.md, plus the relevant feature and contract. Inspect only affected tests.

## 9. Performance
Mandatory: PERF.md, unity-client.md. Additional: DESIGN.md (caching, data flow), relevant code. Use real Profiler evidence; do not infer device performance from the Editor.

## 10. Capacity and load
Mandatory: CAPACITY.md. Additional: DESIGN.md (data access, caching), api-contract.md. Load when changing request frequency, polling, retries, queries, pools, settlement load.

## 11. Operations
Mandatory: OPS.md. Additional: DESIGN.md (architecture, failure boundaries). Load runbooks only for the matching incident.

## 12. Architectural changes
Mandatory: DESIGN.md, docs/decisions/INDEX.md. Load relevant ADRs, contracts, conventions. Changing an accepted decision needs a superseding ADR and user approval.

## 13. AI workflow reporting
Mandatory: ai/PROMPT-LOG.md, ai/AI-NOTES.md. Load a transcript only when the current report needs it.

## Precedence
PRD.md owns scope. DESIGN.md owns the design summary. ADRs own decision history. The API contract owns interface behavior. Engineering docs own conventions. Source owns actual behavior. Tests are executable evidence. Report disagreements; do not reconcile silently.
