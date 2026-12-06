# External Wallets (Phase 1 — balance-only value)

Design doc: `../planning/wallet-reconciliation.md`. This covers Phase 1 only. Phase 2 (ledger baseline, cost basis, drift reconciliation, Trim System) is not built yet.

## Purpose

Lets a user register a self-custody wallet address (per chain) and get its current market value — on-chain balance × live price — folded into the normal portfolio/rebalancing view, without needing a `Transaction` ledger for crypto.

## Business rules / invariants

- `ExternalWallet` is scoped by `UserId`; one row per `(UserId, Address, Chain)` — unique index enforces this.
- Supported chains: `Ethereum`, `Bitcoin`, `Solana`. Each maps to exactly one ticker (`ETH`/`BTC`/`SOL`). Price is fetched live from Yahoo Finance (`ICryptoPriceClient`/`YahooCryptoPriceClient`, `{ticker}-EUR`), not from the `MarketPrice` table — ETH/BTC/SOL are never `Security` rows, so the Worker's cache never covers them. If Yahoo returns no price for a ticker, `Price` is `0` and the market value will be `0` (not an error).
- `GetWalletValuesAsync` only considers `IsActive = true` wallets.
- Value = `Balance × Price`, computed live on every call — nothing is cached or stored beyond the wallet's address/chain/label.
- A chain-client failure (HTTP error, rate limit, timeout) for one wallet never throws and never affects any other wallet in the same call — that wallet's result is `Status = Unavailable` with a `Reason` string; everything else in the response is unaffected.
- No `Transaction` rows are read or written by this feature. No cost basis, no P&L, no drift/reconciliation against a ledger — that's Phase 2.
- No automated/scheduled syncing — values are only computed when a caller asks (`GET /api/v1/external-wallets/value` or the `get_wallet_value` MCP tool).

## API

- `POST /api/v1/external-wallets` — add a wallet (`address`, `chain`, `label`). Always created active.
- `GET /api/v1/external-wallets/value` — current `WalletValueDto` list for the signed-in user's active wallets.

## MCP tools

- `add_wallet(address, chain, label)`
- `get_wallet_value()`

## Components

- `Shared/Data/Models/ExternalWallet.cs`, `Shared/Data/Configurations/ExternalWalletConfiguration.cs`, migration `AddExternalWallet`.
- `Shared/Repositories/IExternalWalletRepository`/`ExternalWalletRepository`.
- `Infrastructure/Wallets/IChainBalanceClient` + `EthereumRpcBalanceClient` (public JSON-RPC, `ethereum-rpc.publicnode.com`, `eth_getBalance` — no API key; Etherscan was tried first but its free-tier V1 API is deprecated and V2 requires a key), `BlockstreamBalanceClient` (Bitcoin), `SolanaRpcBalanceClient` (Solana) — each a thin typed `HttpClient` wrapper, no retry/caching logic of its own. Each throws a clear `InvalidOperationException` (not a raw `NullReferenceException`) when the response has no balance result, e.g. for a malformed address.
- `Infrastructure/CryptoPrices/ICryptoPriceClient`/`YahooCryptoPriceClient` — same Yahoo chart-API shape as `Babylon.Alfred.Worker/Services/YahooFinanceService.cs`, sets a browser `User-Agent` (Yahoo returns 429 without one — verified live).
- `Features/ExternalWallets/Services/IExternalWalletService`/`ExternalWalletService` — resolves the right `IChainBalanceClient` by `Chain`, calls `ICryptoPriceClient.GetPriceAsync` for price.
- `Features/ExternalWallets/Controllers/ExternalWalletsController`.
- `Babylon.Alfred.Mcp/Tools/ExternalWalletTool.cs`.

## Known gaps (by design, Phase 1)

- No cost basis, no P&L, no Trim System support for crypto yet.
- No reconciliation/drift detection against a ledger (no ledger exists yet).
- No support for chains beyond Ethereum/Bitcoin/Solana.
