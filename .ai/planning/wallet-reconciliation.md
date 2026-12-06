# Self-custody wallet reconciliation

**Status: active (2026-11-06).** Split into two phases — Phase 1 (balance-only value) is next up; Phase 2 (cost basis / P&L / Trim System) is deferred until Phase 1 is live.

## Problem

Crypto holdings (ETH, BTC, SOL) are tracked via the `Transaction` ledger, same model as stocks — FIFO cost basis from imported/manual Buy/Sell/Dividend records. Works cleanly for Trade Republic stocks.

For crypto it's broken down: historical purchases were made on Binance, later moved to Kraken, then to self-custody (currently MetaMask), with untracked transfers, gas fees, and purchases never logged. The ledger no longer reflects reality, and reconstructing exact historical cost basis isn't practical — purchases on Binance/Kraken are off-chain exchange trades; the chain only ever sees the later withdrawal (an address receiving X of an asset, no EUR price attached). Cost basis for exchange-bought crypto can never be recovered from on-chain data alone.

Broader goal: Babylon should be Brian's single consolidated view of wealth, flexible enough to incorporate holdings from multiple external providers (self-custody wallets now; eToro and Revolut later, each their own spec). This spec covers **self-custody wallet reconciliation only** — not tied to any specific wallet software. `ExternalWallet` only needs an address and a chain; it doesn't care whether the key lives in MetaMask, Rabby, a hardware wallet, or anything else. MetaMask is today's concrete instance, not a structural dependency.

Brian's current self-custody holdings span three chains under one MetaMask app: ETH (Ethereum), BTC (Bitcoin), SOL (Solana) — each chain has its own distinct address (MetaMask's "one wallet" UI hides three separate address/key pairs; EVM chains do share one address, but BTC and SOL use different address formats, so this is three `ExternalWallet` rows to reconcile, not one). Any future EVM chain (Polygon, Arbitrum, etc.) would reuse the ETH address — new `Chain` enum value, same address, new balance client.

## Goals

- Give crypto a current market value derived from on-chain balance × live price, without requiring precise historical reconstruction (Phase 1).
- Verify Babylon's recorded crypto holdings match what's actually on-chain (Phase 2, once a ledger baseline exists).
- Give crypto a clean, accurate cost-basis baseline going forward so P&L and the Trim System (Tom Nash, +50%/+100% triggers) work correctly for crypto again (Phase 2).
- Support future transfers between custody sources (Revolut → self-custody, wallet → wallet) without corrupting cost basis (Phase 2).
- Keep the design extensible to additional wallets/chains later (e.g. a hardware wallet) without rearchitecting.

## Non-goals

- No automated/scheduled syncing (Quartz job, stored balance history). Value is computed on-demand when portfolio/rebalancing data is requested — no automation needed.
- No support for arbitrary tokens beyond the three in scope (ETH, BTC, SOL) in this spec (extensible later).
- No eToro or Revolut integration (separate specs).
- No attempt to reconstruct historical on-chain or exchange transactions, in either phase.
- No dropping cost-basis/P&L tracking for crypto long-term — Phase 1 just defers it; Phase 2 (below) still lands the ledger. Pure balance-only forever was considered and rejected (breaks Trim System, which needs cost basis) — see Design decision.

## Phase 1 — balance-only value (build now)

Rebalancing only needs current market value and target %, not cost basis — the north star ("buy/sell to hit target allocations") is fully served without a ledger. Cost basis is only needed for P&L and the Trim System, which can wait.

### Scope

- `ExternalWallet` entity: `Id, UserId, Address, Chain, Label, IsActive, CreatedAt`. Table `external_wallets`. One row per (address, chain) — 3 rows for Brian today.
- Chain balance clients (`Infrastructure/`), one per chain behind `IChainBalanceClient.GetBalanceAsync(address) → decimal`:
  - **Ethereum** — Etherscan public API.
  - **Bitcoin** — Blockstream Esplora API (`blockstream.info/api`).
  - **Solana** — public JSON-RPC (`api.mainnet-beta.solana.com`), `getBalance`.
- `Features/ExternalWallets/`: `IExternalWalletValueService`/impl — for each active wallet, fetch on-chain balance, fetch current price (reuses existing market price lookup), return `{ ticker, balance, pricePerUnit, marketValue }`. No ledger comparison, no drift, no status — that's Phase 2.
- Surfaced as an extra field on crypto positions in `get_portfolio` / rebalancing, and feeds target-% / buy-sell amounts same as any other held security.
- Endpoint: `GET /api/v1/external-wallets/value` (or folded into existing portfolio response — decide at build time, keep it a thin addition either way).
- MCP tool: `get_wallet_value` (naming to revisit — avoid implying "reconciliation" before Phase 2 exists).

### Error handling

Same rule as Phase 2 below: a chain client failure never degrades the rest of the portfolio response — that wallet's value is `unavailable` with a reason, others unaffected.

### Testing

- Each chain balance client: mocked HTTP — normal balance, empty wallet, API error, rate limit.
- `IExternalWalletValueService`: unit tests — normal value calc, one client failing while others succeed, wallet with zero balance.
- Integration test: value endpoint with chain clients mocked.

### Phase 1 done when

`get_portfolio` / rebalancing shows a market value for each of Brian's 3 wallets, sourced from live chain balance × live price, with no `Transaction` rows involved.

## Phase 2 — ledger, cost basis, reconciliation (deferred until Phase 1 is live)

### Design decision: thin forward-only ledger, not full on-chain reconstruction or balance-only forever

Considered three options:
1. **Balance-only, permanently** — no ledger ever, no cost basis, no P&L for crypto. Rejected as a permanent state: breaks the Trim System goal. (Adopted temporarily as Phase 1, above — not the same as this rejection; Phase 1 is a staging step toward Phase 2, not the end state.)
2. **Full on-chain reconstruction** — derive cost basis by aggregating historical on-chain transactions, no Babylon-side ledger. Rejected: on-chain data never carries the EUR price paid for exchange purchases (Binance/Kraken trades are off-chain), so this can't actually produce a cost basis for existing holdings.
3. **Thin forward-only ledger (chosen)** — one opening `Buy` transaction per asset today (baseline), then log only new buys/transfers by hand from here, same bookkeeping already required for stocks. No attempt to reconstruct the past.

### Data model additions

`TransactionType` enum gains a new value: `Transfer`.
- Represents moving holdings between custody sources Brian owns (Revolut → self-custody, wallet → wallet).
- Does not affect cost basis or realized P&L.
- If a network fee was paid in the transferred asset, the fee reduces the oldest FIFO lot's share quantity directly (a quantity shave) — it does **not** flow through the Sell/FIFO-consumption path, so it books zero realized P&L. `TotalAmount`'s switch expression needs a `Transfer` case added (currently falls through to the `Buy`-shaped default, which is wrong — no money moves in a Transfer).

### Components

**`WalletReconciliationService`** (`Features/ExternalWallets/`) — supersedes Phase 1's value service:
- For each active `ExternalWallet` belonging to the user:
  - Fetches on-chain balance via the chain-appropriate client (reuse Phase 1 clients).
  - Computes ledger-derived shares for the matching ticker (reuses existing FIFO logic).
  - Returns: ticker, on-chain balance, ledger balance, drift, status (`Match` / `Drift`).
- Drift tolerance: fixed per-asset constant, not configurable in v1 — chosen small enough to be genuine dust, not a real discrepancy:
  - ETH: 0.0001
  - BTC: 0.00001
  - SOL: 0.001
- **What `Drift` means:** not an error Babylon auto-fixes. It's a signal for Brian to investigate and manually log whatever's missing (a forgotten buy, an airdrop, a gift, a staking reward) as a normal ledger entry. The reconciliation result reports the discrepancy; it never writes a correcting transaction itself.

**Endpoint:** `GET /api/v1/external-wallets/reconciliation` (replaces/extends Phase 1's `value` endpoint)
- Returns reconciliation results for the signed-in user's active wallets.
- Exposed via MCP tool `get_wallet_reconciliation` (replaces Phase 1's `get_wallet_value`), and optionally surfaced as an extra field on crypto positions in `get_portfolio`.

### Testing (Phase 2 additions)

- `WalletReconciliationService`: unit tests — exact match, drift within tolerance, drift beyond tolerance (per asset, since tolerances differ), ticker with no ledger history at all, one chain client failing while others succeed.
- Integration test: reconciliation endpoint with chain clients mocked.
- `Transfer` transaction type: verify it does not affect cost basis or generate P&L, and correctly shaves the fee off the oldest lot's quantity when present. Verify `TotalAmount` returns 0 for `Transfer` (no money changes hands) even when a fee is set.

### Migration (one-time, manual — not a coded feature)

Operational step Brian performs once per asset (ETH, BTC, SOL), not an automated migration in code:

1. Record the actual current balance for the asset (via the relevant chain explorer or the wallet itself).
2. Delete existing `Transaction` records for that asset — their cost basis no longer reflects reality (Binance → Kraken → self-custody, with untracked transfers and gas fees).
3. Insert one opening `Buy` transaction: quantity = real balance today, price = market price today. This becomes the new cost basis baseline.
4. Going forward:
   - Each Revolut purchase is logged as a normal `Buy` transaction (manually, or via a future Revolut CSV importer — separate spec).
   - Each transfer between Brian's own custody sources (Revolut → self-custody, wallet → wallet) is logged as a `Transfer` — no cost basis impact, only fee if applicable.

Trades away precise historical P&L (impossible to reconstruct cleanly — on-chain data never carries the EUR price paid on an exchange) for a clean, accurate baseline from which the Trim System and crypto P&L tracking work correctly again.

Known side effect, accepted as-is: existing `PortfolioSnapshot` rows and any previously computed `RealizedPnL` predate this baseline reset and will look inconsistent with it going forward. They're not purged — they were accurate for their date, just disconnected from the new baseline. Not a cleanup step; documented here only.

## Open questions / future work

- eToro integration: copy-trading CFD exposure, synthetic — not real custody, needs its own data model (not `Transaction`-based, no traditional cost basis). Separate spec.
- Revolut integration: no public API for retail; likely a CSV importer similar to the existing Trade Republic one. Separate spec.
- Multi-wallet support: `ExternalWallet` already models this (one row per address+chain), but UI/aggregation across multiple wallets for the same ticker isn't built in this spec — add when a second wallet for an already-covered asset (e.g. a hardware wallet also holding ETH) actually gets added.
- Solana public RPC rate limits: no real mitigation planned in v1; revisit (e.g. a keyed provider like Helius) if it becomes a practical problem.
- Phase 1 → Phase 2 naming: `get_wallet_value` (Phase 1) vs `get_wallet_reconciliation` (Phase 2) — confirm whether Phase 2 fully replaces Phase 1's tool/endpoint or whether value stays a simpler surface even after reconciliation lands.
