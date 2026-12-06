# Babylon revamp

North star and rules: `../decisions.md`.

## Steps

- [ ] **1. Secure the database** (Brian, manual) — _deferred: RDS treated as dev DB; done as part of the Fly migration_
  Rotate RDS password · restrict SG to Fly egress + own IP · connection string to `fly secrets` · repo private.
  _Done when:_ old password rejected, repo private, no secret in `appsettings*.json`.
- [x] **2. Isolation spike**
  `scripts/claude.sh`: `--setting-sources project,local --strict-mcp-config` + `CLAUDE_CODE_DISABLE_AUTO_MEMORY=1`.
  _Verified:_ no user hooks, no work agents/skills, 0 MCP connectors, no auto-memory; project `CLAUDE.md` loads.
  _Residual:_ org-managed plugins still load (company policy); session transcripts still go to `~/.claude/projects/`.
- [x] **3. Feature audit**
  Table in `audit.md`; cuts applied (build green, 261 tests pass).
  Stale context docs fixed in the same PR.
- [x] **3b. CLAUDE.md amendment**
  Rule 0, north star gatekeeper, lightweight plan → approve → build, Angular rules removed.
## Roadmap — first usable MCP from a babylon session

Order: 4a ∥ 4b ∥ 6 → 6b → (4c ∥ 4d ∥ 7) → 7b → 5 → 8. **Roadmap complete.** Remaining: step 1 (DB security, Brian/manual, deferred to the Fly Postgres migration) and the open questions below.

- [x] **4a. Secure the securities endpoints** — branch `fix/securities-authorize` (merged, #13)
  `[Authorize]` on `SecuritiesController`.
  _Done when:_ unauthenticated calls get 401, with tests.
- [x] **4b. Backend rebalancing** — branch `feat/rebalancing-targets` (merged, #15)
  `AllocationStrategy` repository + target endpoints; wire targets into `PortfolioService` → `PortfolioCalculator` (currently nulls).
  _Done when:_ positions return target %, deviation, status and € buy/sell, with tests.
- [x] **4c. Rebalancing gaps (found in 4b)** — branch `fix/rebalancing-gaps` (merged, #18)
  Price worker selects securities from `AllocationStrategies` only, so held securities without a target never get prices. Targets on unheld securities produce no "buy" line.
  _Done when:_ worker prices held ∪ targeted securities, and targeted-but-unheld securities appear with a buy amount.
  _Fixed:_ `MarketPriceRepository.GetSecuritiesNeedingUpdateAsync` now unions targeted securities with securities held (net shares > 0) across all users, instead of targets-only. `PortfolioService.GetPortfolio`/`CreatePositionsAsync` now seed a zero-shares entry for every targeted security with no transactions, so it survives the open-position filter and produces a positive `RebalancingAmount` from 0% current allocation. TDD throughout; 365/367 tests pass (2 pre-existing skips).
- [x] **6. MCP auth spike** — branch `spike/mcp-oauth` (merged, #16)
  Own project `Babylon.Alfred.Mcp` (Worker pattern, own Fly app `babylon-mcp`): `/mcp` + `whoami`, metadata, DCR, PKCE S256, single-use codes, rotating refresh, own signing key. Findings and manual steps: `mcp-auth-spike.md`.
- [x] **4d. Worker ships the API's config** — branch `fix/worker-appsettings-exclusion` (merged, #19)
  Worker publish output contains the Api's `appsettings.json`, not its own, so production Worker likely runs on API config. Apply the same exclusion as `Babylon.Alfred.Mcp.csproj` after checking which settings the Worker needs.
  _Done when:_ Worker publish output contains only the Worker's own `appsettings*.json` and the Worker still starts.
  _Found:_ confirmed by direct repro — published `appsettings.json` was Api's file verbatim (wrong Serilog sinks, Api's Auth/CORS/Rebalancing sections, missing Worker's Quartz logging). Root cause was two-fold: Worker (plain `Microsoft.NET.Sdk`, not `.Web`) never had its own appsettings copied to begin with — it was only ever reaching the output via Api's transitive copy. Fix: copied the Mcp exclusion targets (`_ApiAppSettingsPath` + `ExcludeApiAppSettingsFromOutput`/`FromPublish`) AND added explicit `<None Include="appsettings.json" CopyToOutputDirectory=.../>` items so Worker's own file is actually copied. Verified via `dotnet publish` + content diff + running the published binary (clean startup, correct Serilog file sink). 361/363 tests pass.
- [x] **6b. MCP auth hardening + first connect** — before any real client connects
  Nullable `ClientId` on refresh tokens (manual migration) so REST logins don't revoke MCP sessions and `/auth/refresh` rejects MCP tokens. Create `babylon-mcp` with its own secrets, deploy, scale to 1 machine, add the CI deploy job, connect Claude Code, call `whoami`.
  _Done when:_ Claude Code calls `whoami` against `babylon-mcp` as Brian, and a web login doesn't disconnect it.
  _Progress:_ `ClientId` column + code done, migration `20261014090909_AddClientIdToRefreshToken` applied to `babylon_dev` on 2026-10-16 (357 tests pass). `babylon-mcp` Fly app created, secrets set (own `Authentication__Jwt__SecretKey`, shared DB), deployed via `fly.mcp.toml`, scaled to 1 machine, shared v4 + dedicated v6 IPs allocated, CI deploy job added to `deploy.yml`. Smoke tests pass: 401 + `WWW-Authenticate` on `/mcp`, AS metadata on `/.well-known/oauth-authorization-server` (both verified via direct IP, bypassing Brian's local DNS). Google Cloud console origins added (`https://babylon-mcp.fly.dev`, `http://localhost`, `http://localhost:5100`) on the existing OAuth client. `claude mcp add` run (local config, project `babylon-api`).
  _Resolved (2026-10-19):_ root cause of the connect failure was Brian's home router/ISP DNS (not the VPNs, which were a red herring) failing to resolve some `*.fly.dev` hosts. Fixed by forcing `networksetup -setdnsservers Wi-Fi 1.1.1.1 8.8.8.8` on his Mac. `claude mcp add` connects; Google sign-in completed (confirmed via Fly logs: real email + userId, `McpAuthorize` succeeded, `initialize` + `tools/list` completed).
  _Done (2026-10-19):_ `whoami` called from Claude Code against `babylon-mcp`. Response: "Works. userId `a1b2c3d4-e5f6-4a5b-8c9d-0e1f2a3b4c5d`, email matches you. MCP auth good."
- [x] **7. MCP tools (read-only first)** — after 4b and 6 merge
  `get_portfolio`, `get_transactions`, `get_targets`, `get_rebalancing` as thin adapters + shared runtime context file. Write tools later.
  _Done when:_ Claude Code and ChatGPT give the same rebalancing answer.
  _Done:_ All four tools built TDD-first in `Babylon.Alfred.Mcp/Tools/`, each a static method that throws `UnauthorizedAccessException` if unauthenticated, otherwise delegates to the matching Api service (`IPortfolioService`, `ITransactionService`, `IAllocationService`) scoped by `user.GetUserId()` — zero business logic in the MCP layer. `get_rebalancing` is a thin projection over `get_portfolio`'s positions (`RebalancingLineDto`), no new math. Shared runtime context: `.ai/mcp-context.md` (tool descriptions + money-math/threshold rules for the LLM), copied into the Mcp project's output/publish dir via csproj `<None>` item and loaded into `McpServerOptions.ServerInstructions` at startup. 373/375 tests pass (2 pre-existing skips). Not yet done: confirming ChatGPT actually surfaces `ServerInstructions` (open question below) and live verification against `babylon-mcp` — pending redeploy.
- [x] **7b. Wire MCP into babylon sessions**
  Repo `.mcp.json` pointing at `https://babylon-mcp.fly.dev/mcp`; `scripts/claude.sh` adds `--mcp-config .mcp.json` (keeps `--strict-mcp-config`).
  _Done when:_ a `scripts/claude.sh` session lists only the babylon MCP server and can call it.
  _Done:_ `.mcp.json` added at repo root (`{"mcpServers":{"babylon":{"type":"http","url":"https://babylon-mcp.fly.dev/mcp"}}}`). `scripts/claude.sh` uses `--mcp-config=.mcp.json` (equals form — space form let `--mcp-config` greedily swallow the next CLI args as extra config file paths, breaking `claude.sh mcp list`). Verified via `./scripts/claude.sh mcp list`: `babylon` connects; only other servers listed are the known org-managed `claude.ai` connectors (documented residual from step 2's isolation spike, not from `.mcp.json`).
- [x] **5. Trade Republic CSV import**
  Deterministic parser, fingerprint dedup, anonymised fixtures.
  _Done when:_ re-importing the same file adds zero rows.
  _Done:_ `Features/Import/` — `TradeRepublicCsvParser` (pure, hand-rolled quoted-CSV split, no new dependency) maps `BUY`/`SELL`/`DIVIDEND` rows to `ParsedCsvRow`; `CASH`-only rows (`INTEREST_PAYMENT`, `TRANSFER_INBOUND`) are skipped — out of scope, no cash-import decision made. `symbol` column is an ISIN, resolved via `ISecurityRepository.GetByIsinAsync`; unknown ISIN → row reported as an `ImportResult.Errors` entry, not imported. Dividend gross/tax math stays in `DividendCalculator` (parser only computes net = gross − tax and passes it through `CreateTransactionRequest.TotalAmount`, no duplicated money math). Dedup: TR's own `transaction_id` UUID used directly as `Transaction.ImportFingerprint` (no hashing needed) — new nullable `ImportSource`/`ImportFingerprint` columns, unique partial index on `(UserId, ImportFingerprint)` (migration `20261020140414_AddImportFieldsToTransaction`, applied). `CsvImportService` pre-filters already-imported fingerprints, then calls the existing `ITransactionService.CreateBulk` for the rest — reuses FIFO/oversell validation, no new money math in the import layer. `POST /api/v1/imports/trade-republic` (multipart file). Format discovered from Brian's real `~/Downloads/Transaction export.csv` (read-only, never copied into the repo); test fixture `trade-republic-sample.csv` is synthetic (fake ISINs, dates, amounts), not derived from the real file's values. 384/386 tests pass (2 pre-existing skips).
  _Added (2026-10-20):_ exposed the same import as an MCP write tool, `import_trade_republic_csv` (`Babylon.Alfred.Mcp/Tools/ImportTool.cs`), since this will be a recurring Claude-chat interaction, not a one-off — thin wrapper over `ICsvImportService`, same dedup-by-fingerprint guarantee makes repeat calls safe. First write tool in the MCP server (prior tools were read-only per step 7). 386/388 tests pass.
  _Fixed (2026-10-21):_ first real import attempt failed, 72/72 rows errored "No security found for ISIN" — root cause was every `Security.Isin` being `NULL` (the ISIN backfill was apparently never run; matches the 2 pre-existing skipped `SecurityIsinBackfillTests`), not a venue/ISIN-mismatch issue. Not a code bug — the error-on-unknown-ISIN behavior is by design (no Yahoo-by-ISIN lookup exists, don't auto-create from partial data). One-time data fix: backfilled `Isin` on 20 securities via direct `UPDATE`, matched against the real TR export by name, using transaction count to disambiguate duplicate tickers for the same company (e.g. `3V64.DE` Visa with 62 txns over `3V64.F` with 0). Verified live: re-run import succeeded, `whoami`/`get_portfolio`/etc. all confirmed working against `babylon-mcp`. 6 securities in the file (not present in the TR export sample read) still have no ISIN — Enphase, NextEra, two iShares ETFs, Mercedes, Disney — fix if/when they show up as import errors.
- [x] **8. Profiling**
  Profile table (markdown, raw answers, rubric version), question guide + rubric in repo, `get_profiling_guide` tool, `get_profile` / `save_profile`, `set_allocation_targets` with confirmation.
  _Done when:_ a Claude interview ends with a confirmed profile, and ChatGPT reads the same profile back unchanged.
  _Design:_ `../features/profiling.md` (approved 2026-10-20). No `start_profiling` MCP prompt — simplified to an on-demand `get_profiling_guide` tool instead (no `McpServerPrompt` usage exists anywhere in the repo yet; keeps the pattern consistent with the other tools).
  _Done (2026-10-21):_ `InvestorProfile` entity (PK=`UserId`, table `investor_profiles`, mirrors `CashBalance`'s 1-row-per-user shape), migration `AddInvestorProfile` applied. `IInvestorProfileRepository`/`InvestorProfileRepository` (`GetByUserIdAsync`/`AddOrUpdateAsync`, mirrors `ICashBalanceRepository` exactly). New `Features/Profiling/` slice: `IInvestorProfileService`/`InvestorProfileService` (required-field validation on `SaveProfile`, all-null `InvestorProfileDto` when nothing saved yet — not an error state). `.ai/profiling-guide.md` — real content (6 risk-tolerance MC questions + rubric, 5 plain-fact questions), copied into the Mcp project's output/publish via the same csproj `<None Include>` mechanism as `mcp-context.md` (Dockerfile needed an explicit `COPY .ai/profiling-guide.md` too — same build-context gap hit by `mcp-context.md` in step 7). `InvestorProfileTool.cs` holds all three profile tools (`get_profiling_guide`, `get_profile`, `save_profile`) per the new domain-grouped MCP tool-file convention; `get_profiling_guide`'s file read is factored into a testable `ReadGuideFile(path)` so both the happy path and the missing-file case (throws `FileNotFoundException`, no silent fallback) are unit tested without faking `AppContext.BaseDirectory`. `set_allocation_targets` added to the existing `TargetsTool.cs` — thin wrapper over `IAllocationService.ReplaceTargets`, zero new business logic; **full replace, not a merge** (confirmed with Brian: targets are never written into profile markdown, `AllocationStrategy` stays the single source of truth). 404/406 tests pass (2 pre-existing skips). Reconciled a stale `start_profiling` MCP-prompt reference in `decisions.md` (now correctly says `get_profiling_guide` tool) and recorded the domain-grouped MCP tool-file convention there.
  _Renamed (2026-10-21):_ `Profile` → `InvestorProfile` throughout — too generic, risked colliding with a future user-settings/display-profile feature. Dropped and regenerated the migration (zero rows existed yet, nothing to lose) rather than carrying a rename migration.
  _Verified live (2026-10-21):_ Claude interview ran end-to-end against deployed `babylon-mcp` — `get_profiling_guide` → interview → confirm → `save_profile`. Confirmed via direct DB query: one row in `investor_profiles`, `UserId` matches Brian's known id, `RubricVersion=v1`, `ProfileMarkdown` 1719 chars / `RawAnswers` 1376 chars (non-empty, not placeholder). Half of the done-when criterion met. ChatGPT readback half parked — Brian doesn't use ChatGPT yet.

- [ ] **9. Self-custody wallet reconciliation (Phase 1 — balance-only value)**
  Design: `wallet-reconciliation.md`. `ExternalWallet` entity (address + chain, 3 rows: ETH/BTC/SOL), chain balance clients (Etherscan/Blockstream/Solana RPC), on-demand value calc (chain balance × live price, no ledger), `get_wallet_value` MCP tool.
  _Done when:_ `get_portfolio`/rebalancing shows a market value for each of Brian's 3 wallets, sourced from live chain balance × live price, with no `Transaction` rows involved.
  Phase 2 (ledger, cost basis, drift reconciliation, Trim System) deferred — same design doc, built once Phase 1 is live.

## Open questions
- Does ChatGPT honour MCP server instructions? Fallback: resource / `get_context` tool. (step 7)
- Before promoting any rule to structured data: define its inputs, output and precedence vs rebalancing. (after step 8)
- Phase 1 → Phase 2 wallet tool/endpoint naming: does Phase 2 replace `get_wallet_value`/`.../value`, or does value stay a simpler surface alongside reconciliation? (step 9)

## Closed questions
- Add Client ID Metadata Documents? — **Skipped** (2026-10-21). See `../decisions.md` rejected alternatives.
