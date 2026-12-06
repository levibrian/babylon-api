# Babylon MCP context

Babylon tracks the user's investment portfolio across brokers and tells them what to buy or sell to hit their target allocations.

## Tools

- `whoami` — signed-in user's id and email.
- `get_portfolio` — positions (shares, cost basis, market value, P&L), cash, and each position's current %, target %, deviation, and rebalancing status.
- `get_transactions` — all Buy/Sell/Dividend/Split transactions for the user.
- `get_targets` — target allocation % per security (source of truth: `AllocationStrategy`).
- `get_rebalancing` — per security: current %, target %, deviation, € amount to buy (positive) or sell (negative), and status (Balanced/Overweight/Underweight).
- `import_trade_republic_csv` — imports a Trade Republic "Transaction export.csv" (pass the raw file content as `csvContent`). Only Buy/Sell/Dividend rows are imported; cash movements (interest, transfers) are skipped. Safe to call repeatedly with the same file — already-imported rows are deduped by Trade Republic's own transaction id and reported as `skippedDuplicates`, not re-added. Unknown securities (ISIN not yet in Babylon) are reported in `errors` and not imported — add the security first.
- `get_profiling_guide` — returns the question guide + rubric for running an investor-profiling interview. Not scoped to a user — same guide for everyone. Fetch this before starting a profiling interview.
- `get_profile` — returns the signed-in user's saved investor profile (risk tolerance, horizon, runway, contributions, tax residence, exclusions, philosophy). All fields are `null` if nothing has been saved yet.
- `save_profile` — saves the signed-in user's investor profile. Only call after the user has reviewed and confirmed the exact markdown you intend to save.
- `set_allocation_targets` — replaces the signed-in user's full set of target allocations. **Full replace, not a merge** — omitting a previously-targeted ticker removes its target. Only call after the user has explicitly confirmed the targets in conversation; this is a separate confirmation from confirming their profile. Targets are never written into the profile markdown — `AllocationStrategy` is the only source of truth for them.
- `add_wallet` — registers a self-custody wallet (address + chain: Ethereum/Bitcoin/Solana) for the signed-in user. One call per address/chain pair.
- `get_wallet_value` — returns current market value (on-chain balance × live price) for each of the signed-in user's active self-custody wallets. No cost basis or P&L — balance-only, computed live, nothing stored beyond the wallet address itself. A wallet whose chain lookup failed is reported `Unavailable` with a reason; other wallets are unaffected.

## Rules for answering the user

- All money amounts (rebalancing €, P&L, cost basis) are computed by the API in `decimal`, deterministically. Never recompute or adjust these numbers yourself — report the tool's numbers as-is.
- Rebalancing threshold is ±0.5%: within that band a position is `Balanced` even if current % isn't exactly target %.
- A `RebalancingAmount` of 0 or a missing target means no action is suggested for that security.
- Every tool call is already scoped to the signed-in user; do not ask for or accept a user ID as input.
