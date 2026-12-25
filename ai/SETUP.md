# AI setup — what was configured and why

| Item | What it is | Why it exists |
|---|---|---|
| `AGENTS.md` | Standing rules for any coding agent in this repo | Priorities (correctness > speed), context-management policy (never read all docs), integrity rules (client never scores/pays), workflow and reporting requirements |
| `docs/INDEX.md` | Task → minimum-document routing table | Keeps every session's context small; the repo's docs are read selectively, never recursively |
| `docs/decisions/CHOICES.md` | Decision log D1–D24 with dates | New sessions read this instead of re-asking settled questions |
| `docs/decisions/ADR-*` | Lightweight MADR records | Preserves alternatives/trade-offs; ADRs are Proposed until explicitly Accepted |
| `docs/contracts/api-contract.md` | The API contract | Single source both client and stub code against; prevents endpoint-behavior guessing |
| `inputs/brief.md` | Starting Line | A big prompt with my managed assumptions gotten from Sonnet5.5 (Claude free) |
| `README.md` | Project and repository explanation | A summary of base knowledge to have for the repository |
| Phase-gated workflow | Plan → decision gates → structure → docs → code, user approval at each stop | Keeps a limited AI budget on decided work instead of speculative generation |

Unity MCP (Built-in) was used (com.unity.ai.assistant)
No hooks, custom skills; the repo rules live in `AGENTS.md` and the docs index.
