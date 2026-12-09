# Features Index — Babylon Alfred API

## Feature Map

| Feature | Status | File | Summary |
|---------|--------|------|---------|
| **Investments** | Production | [investments.md](investments.md) | Core feature. Portfolio tracking, transactions (Buy/Sell/Dividend/Split), securities, cash, FIFO cost basis, realized PnL, portfolio history. Rebalancing math exists in `PortfolioCalculator` but is not wired up yet. |
| **Authentication** | Production | [authentication.md](authentication.md) | JWT + Google OAuth. Unified accounts (one email = one user). Refresh tokens, account linking. |
| **Worker** | Production | [worker.md](worker.md) | Quartz.NET background jobs. Price fetching (hourly), portfolio snapshots (hourly+15m), realized PnL backfill (daily 3AM). |
| **Infrastructure** | Production | [infrastructure.md](infrastructure.md) | Yahoo Finance integration: security search and metadata. |
| **Import** | Production | [import.md](import.md) | Trade Republic CSV import. Deterministic parser, ISIN→security resolution, fingerprint dedup, reuses `TransactionService.CreateBulk`. |
| **Startup** | Internal | _(see architecture.md)_ | Health check endpoint, root DI registration (`RegisterFeatures()`). |
| **Profiling** | Production | [profiling.md](profiling.md) | Investor profile (risk tolerance, facts, philosophy) via LLM-led MCP interview. `get_profiling_guide`, `get_profile`, `save_profile`, `set_allocation_targets`. |
| **External Wallets** | Production (Phase 1) | [external-wallets.md](external-wallets.md) | Self-custody wallet (ETH/BTC/SOL) balance-only market value — on-chain balance × live price, no ledger. `add_wallet`, `get_wallet_value`. Phase 2 (cost basis/reconciliation) not built yet. |
| **Revolut X Import** | Production | [revolut-x-import.md](revolut-x-import.md) | Revolut X crypto transactions via the connector + Claude (MCP tool `import_revolut_x_transactions`, no credentials stored). Introduces `Broker` on `Transaction`/`CashBalance`, FIFO per broker, HYPE valued in EUR via `Security.QuoteCurrency` + FX. Pending: AC verification against real balances. |

---

## Cross-Feature Rules

- Features do **NOT** depend on each other
- Cross-cutting logic only goes in `Shared/`
- New features must be wired into `Features/Startup/Extensions/ServiceCollectionExtensions.RegisterFeatures()`
- New features must get a file in `.ai/features/`
