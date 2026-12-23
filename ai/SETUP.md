# AI setup — what was configured and why

| Item | What it is | Why it exists |
|---|---|---|
| `AGENTS.md` | Standing rules for any coding agent in this repo | Priorities (correctness > speed), context-management policy (never read all docs), integrity rules (client never scores/pays), workflow and reporting requirements |
| `CLAUDE.md` | One line: `@AGENTS.md` | Makes Claude Code load the same rules without a second copy |
| `docs/INDEX.md` | Task → minimum-document routing table | Keeps every session's context small; the repo's docs are read selectively, never recursively |
| `docs/decisions/CHOICES.md` | Decision log D1–D24 with dates | New sessions read this instead of re-asking settled questions |
| `docs/decisions/ADR-*` | Lightweight MADR records | Preserves alternatives/trade-offs; ADRs are Proposed until explicitly Accepted |
| `docs/contracts/api-contract.md` | The API contract | Single source both client and stub code against; prevents endpoint-behavior guessing |
| `.gitignore` (inputs/) | Excludes `inputs/` (hiring brief, bootstrap prompt) | Private source material stays out of the deliverable |
| Phase-gated workflow | Plan → decision gates → structure → docs → code, user approval at each stop | Keeps a limited AI budget on decided work instead of speculative generation |

No hooks, custom skills or MCP servers were configured; the repo rules live in `AGENTS.md` and the docs index.
