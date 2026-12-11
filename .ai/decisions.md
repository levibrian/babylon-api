# Decisions

## Rule 0 — Keep it simple. Always.
Overrides everything else. If a simpler option works, take it.

## North star
> One place for all my holdings across brokers that tells me exactly what to buy and sell to hit my target allocations.

Every feature must serve this sentence. If it doesn't, it goes to `ideas.md`.

## Decisions

| Area | Decision |
|---|---|
| Agent | Amend `CLAUDE.md` in this repo. Babylon-only. Short plan → approval → build. Pushes back once on off-north-star ideas, then defers. |
| Isolation | Start sessions with `scripts/claude.sh` (project/local settings only, no MCP connectors, no auto-memory). Nothing in `~/.claude`. |
| Planning | One markdown file per initiative in `.ai/planning/`, plus `decisions.md` and `ideas.md`. |
| Feature docs (ways of working, 2026-12-09) | Each feature is one file in `.ai/planning/<feature>.md` following `_template.md`, with 4 sections that drill down from business to tech: **1 Negocio** (Brian: problem, why now, expected result, north-star link, scope, priority; gate: worth it?), **2 Producto** (Brian + product Claude: concepts, numbered rules R1…, flows, MCP contract, phases with done-when, acceptance criteria `AC-<CODE>-n` with concrete numbers, dated decisions; gate: Definition of Ready = no open questions, every rule covered by an AC, every phase has done-when), **3 Tech** (written by the babylon-api agent from section 2: data model, services, payloads, AC→test plan, risks, PR order; gate: Brian approves), **4 Estado** (phase, status, PR). Once built, current rules move to `.ai/features/<feature>.md` (as-built) and the planning file stays as history. The product thread only writes under `.ai/`; code is the agent's. The Product Hub artifact mirrors these files and is the product source of truth for tracking. |
| Repo | Private. |
| Targets | `AllocationStrategy.TargetPercentage` is the single source of truth. Recurring schedules are the contribution plan only. |
| Rebalancing | € buy/sell per position, computed in the backend (`decimal`, deterministic). LLMs never do the math. |
| Audit | One bounded pass: keep/cut/park table vs the north star. Not a revamp. |
| Code | Refactor in place, never rewrite. FIFO calculators are the trusted base. |
| Adapters | REST controllers and MCP tools are thin; all logic lives in services. No frontend-specific shapes. |
| CSV import | Trade Republic first. Deterministic parser, fingerprint dedup, anonymised fixtures only. |
| MCP context | One runtime context file in the repo, served by the MCP server to Claude and ChatGPT alike. |
| Database | AWS RDS = development database for now. Hardening (secrets, network, encryption at rest) happens as part of the Fly Postgres migration. |
| Sequence | Securities auth fix ∥ backend rebalancing ∥ MCP auth spike → MCP tools → session wiring → TR CSV → profiling. DB hardening rides with the Fly migration. |
| Per-user | Every query and MCP tool is scoped by `UserId`. No onboarding/billing for other users yet. |
| User profile | Stored in the database, one row per user: profile markdown (fixed section headings), raw interview answers, rubric version, `updated_at`. Served via MCP; the LLM reasons over it. |
| Question guide + rubric | Shared by all users, so it lives in the repo (versioned, reviewed, deployed with the API), not in the database. |
| Profiling | LLM-led interview, guide fetched via MCP tool `get_profiling_guide` (not a `McpServerPrompt` — no prompt usage exists anywhere in the repo, so this keeps the pattern consistent with every other capability) → `save_profile`. Mostly everyday-life questions; personality is inferred, never asked in finance terms. Plus a few plain fact questions for what can't be inferred: horizon, months of runway without income, contributions, tax residence, hard exclusions. No jargon. |
| MCP tool files | Grouped by domain, not strictly one-tool-per-file: a file may hold multiple related tools (e.g. `InvestorProfileTool.cs` holds `get_profiling_guide`/`get_profile`/`save_profile`; `set_allocation_targets` joins the existing `TargetsTool.cs`). Avoids single-method file sprawl as the tool count grows. |
| Profile confirmation | The interview ends by showing the user its interpretation; nothing is saved until they confirm or correct it. |
| Shared rubric | The guide defines the profile dimensions and how answers map to them, so Claude and ChatGPT read the same answers the same way. Raw answers are kept so profiles can be re-derived when the rubric changes. |
| Target guardrail | The interview may suggest targets; they reach `AllocationStrategy` only via `set_allocation_targets` after explicit user confirmation. |
| Actionable rules | Any rule that outputs an amount or buy/sell moves into structured data computed by the API, once acted on with real money. |
| MCP hosting | Own project `Babylon.Alfred.Mcp` in the same solution, own Fly app (`babylon-mcp`), Worker pattern: references the Api project and calls its services in-process. Own JWT signing key. |
| MCP auth | OAuth (authorization code + PKCE) only, login via existing Google sign-in. Dynamic Client Registration; strict redirect URI allowlist. Works in Claude Code, claude.ai, Desktop and ChatGPT. |
| Auth server | Minimal authorization server in the MCP service, confirmed by the spike (~650 lines). Hosted fallback if real-client testing fails: WorkOS AuthKit. |
| Product principle (2026-12-11) | Seamless first, with 100% transparency, and the user always in control. Babylon prepares everything it can by itself, tells the user everything it did, and asks for the fewest inputs possible (ask for data only when it isn't there). Anything that changes what Babylon tracks (e.g. adding or removing a wallet) is proposed pre-filled and needs the user's yes: never done silently. |
| In-house first (2026-12-11) | Prefer building integrations in-house over depending on third-party aggregators (a fintech product keeps as much as possible in-house). Wallet chain readers are our own: EVM (all EVM networks + ERC-20), Bitcoin, Solana (+ SPL), HyperCore — public APIs, no keys. Existing price/FX sources (Yahoo, Frankfurter) stay. |
| Wallet reconciliation phasing | Phase 1 (balance-only market value: chain balance × live price, no ledger) is built. Phase 2 was redefined on 2026-12-09: transfers between Revolut X and registered wallets, no P&L or cost for wallets (no ledger, no drift reconciliation). See `planning/wallet-reconciliation.md`. |

## Rejected alternatives

| Alternative | Why not |
|---|---|
| Separate personal-planning repo | One project; more to maintain. |
| plan + stories + HTML (work-style) | Three files drift without enforcement tooling. |
| Three files per feature (business/product/tech) | Same drift risk; one file with three sections keeps the drill-down without it (2026-12-09). |
| `feature.html` | Noisy diffs, needs a template. Markdown renders everywhere. |
| Targets derived from recurring amounts | Targets shift silently when contributions pause or change. |
| LLM maps the CSV columns | Non-deterministic money data. |
| MCP first | Would expose a rebalancing endpoint that returns nulls. |
| Full rewrite / revamp | That's how the previous redesign died. |
| Logging every override | Brian's call: defer without a record. |
| Plan-only agent | Two agents, two configs, double the drift. |
| User-level `CLAUDE_CONFIG_DIR` alias | Brian wants nothing stored outside the repo. |
| Rules applied by the LLM from prose | Claude and ChatGPT would compute different sell amounts. |
| MCP service calling the REST API over HTTP | Token forwarding, retries and an extra hop; the Worker pattern gives the same isolation without them. |
| MCP inside the API process | No failure isolation: the public OAuth server and MCP traffic would share the REST API's process and signing key. |
| Finance-quiz questions ("bonds or ETFs?") | People misjudge their own risk appetite; behaviour is more honest. |
| Inferring horizon, runway and tax from personality | Willingness to take risk is not capacity for it; guessing these is guessing about money. |
| Profile as a file in the API | Per-user data belongs in the database. |
| API-driven fixed questionnaire | More code (questions, answers, flow) and can't adapt to answers. |
| Pre-registered OAuth client IDs | Manual setup per client and per user. |
| Client ID Metadata Documents (now) | Spec-preferred over DCR, but no MCP client (Claude, ChatGPT) uses it yet — would be code nothing calls. Revisit if a client ever requires it. |
| Personal access token with manual refresh | Web connectors don't accept custom headers; would be thrown away once OAuth lands. |

## Known risks
- Work Claude account sees personal portfolio data.
- No override log: drift is only visible from memory.
- Yahoo Finance v8 is unofficial; prices can silently go stale.
- AWS RDS is treated as a development database (holding real data): public password, open security group and no encryption at rest are accepted until the Fly migration.
