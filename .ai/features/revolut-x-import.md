# Revolut X Import Feature

## Overview

Imports Revolut X crypto transactions via the Revolut X connector (called by Claude, not by Babylon directly — no credentials stored). Reuses `TransactionService.CreateBulk`/`Delete` for all money math, FIFO and oversell validation. Introduces `Broker` as a first-class concept on `Transaction` and `CashBalance`, so Trade Republic and Revolut X never mix cost basis or cash. Design history, decisions and open questions: `../planning/revolut-x-import.md`.

---

## Component Inventory

| Layer | Components |
|-------|-----------|
| Services (2) | `RevolutXImportService`, `RevolutXTransactionParser` (pure, no DI) |
| Shared | `SupportedBrokers` (allow-list), `ParsedRevolutXRow` |
| MCP tool | `import_revolut_x_transactions` |

No REST endpoint — MCP-only (the connector only exists in the Claude app).

---

## Revolut X connector shape (`revx_get_transaction` detail)

| Field | Detail |
|-------|--------|
| `type` | `buy`, `sell`, `send`, `receive`, `stake`, `un_stake`, `reward`. Only `buy`/`sell` import. |
| `status` | `pending`, `completed`, `cancelled`, `failed`, `reverted`. Only `completed` imports; `reverted` on an already-imported id deletes that transaction. |
| `source` / `destination` | Amounts as decimal strings (never `double`). `destination.fee` (buy only) is the fee in crypto units. |
| `processed_date` | UTC timestamp, kept with full precision (several buys can land the same day). |

## Business Rules

1. **R1 · Tool contract.** `import_revolut_x_transactions` returns `imported`, `skippedDuplicates`, `errors`, `reverted` — same shape as `import_trade_republic_csv` plus `reverted`.
2. **R2 · Mapping by type.** `buy` → Buy (net units = `destination.amount`); `sell` → Sell (units = `source.amount`); `send`, `receive`, `stake`, `un_stake`, `reward` → `errors` (no real case yet — build when one shows up, see External Wallets Phase 2 for `send`).
3. **R3 · Timestamp** = `processed_date`, UTC, with time-of-day precision.
4. **R4 · Status.** Only `completed` rows import. A `reverted` id that was already imported is deleted via `TransactionService.Delete` (reverses cash) and reported in `ImportResult.Reverted`.
5. **R5 · Dedupe** by Revolut X's own transaction id, stored directly as `Transaction.ImportFingerprint` (`ImportSource = "RevolutX"`) — same columns and unique partial index as the Trade Republic import. Re-importing adds zero rows.
6. **R6 · Fee (buys only).** Read from `destination.fee` (crypto units), never a fixed %. `FeesEur = source.amount × fee ÷ (destination.amount + fee)`; `SharePrice = (source.amount − FeesEur) ÷ shares`, so total cost = `source.amount` exactly (fee included once, not double-counted). Fee is **not** stored on sells yet — open question below.
7. **R7 · Securities.** BTC/ETH/SOL/LINK → `{TICKER}-EUR`; HYPE → `HYPE32196-USD` (no `HYPE-EUR` on Yahoo), valued in EUR via `Security.QuoteCurrency` + `FrankfurterFxClient`. A currency with no mapped security → `errors`, doesn't block the rest of the batch.
8. **R8 · Broker.** Every `Transaction` and `CashBalance` row has a `Broker` (`SupportedBrokers`: `"Trade Republic"`, `"Revolut X"`). Existing data backfilled to Trade Republic.
9. **R9 · No Revolut X cash.** The money lives in the user's Revolut account (outside Babylon) and crypto lands directly in Revolut X, so Revolut X has no cash of its own to track: its `CashBalance` stays at 0 and importing a buy debits no broker's cash. Decided 2026-12-09.
10. **R10 · FIFO per broker.** A sell on Revolut X only ever consumes Revolut X lots for that security — never Trade Republic's.

## Fee math example (AC-RVX-4)

€1,000 buy nets 0.0198 BTC with a 0.0002 BTC fee (destination.fee):
`FeesEur = 1000 × 0.0002 ÷ (0.0198 + 0.0002) = €10.00`, `SharePrice = (1000 − 10) ÷ 0.0198`, total cost = €1,000.00 exactly.

## Dedup

`Transaction.ImportSource`/`ImportFingerprint` — the same nullable columns and unique partial index `(UserId, ImportFingerprint)` the Trade Republic import uses, just with `ImportSource = "RevolutX"`. `RevolutXImportService` pre-filters already-imported fingerprints before calling `CreateBulk`.

## Error handling

Unknown currency, and any `send`/`receive`/`stake`/`un_stake`/`reward` row, goes to `ImportResult.Errors` and is excluded from the batch — the rest of the rows still import via one `CreateBulk` call.

## Portfolio integration (Fase C)

- `PortfolioPositionDto.Brokers`: `[{broker, shares, invested, marketValue}]` per security, FIFO run per broker within the position.
- `PortfolioResponse.CashByBroker` alongside the existing `CashAmount` (sum across brokers).
- `TransactionDto.Broker` always set; `ExternalId` set for Revolut X rows.
- `get_rebalancing`: no logic change — it's a thin projection over `get_portfolio`.

## Known gaps / open questions

- **Fee on sells**: unconfirmed whether Revolut X reports it in `source` (crypto) or `destination` (EUR) — no real sell in the history yet. Parser currently uses `Fees = 0` on sells (`RevolutXTransactionParser.ParseSell`). Fix when a real sell shows up.
- **AC-RVX-1, AC-RVX-5, AC-RVX-7** (unit/value match against `revx_get_balances`, HYPE-in-EUR sanity) are verified manually against Brian's real balances, outside the repo — not yet confirmed as of 2026-12-09.
- **v2** (Babylon reads Revolut X directly via API key, scheduled job) is out of scope — v1 stays connector + Claude only.
