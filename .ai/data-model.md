# Data Model — Babylon Alfred API

## Entities

| Entity | Table | Purpose |
|--------|-------|---------|
| User | `users` | Portfolio owner. Local + Google auth. |
| Security | `securities` | Investment instrument (Stock, ETF, Bond, Crypto, etc.). Unique by ticker. `QuoteCurrency` (nullable, null = EUR) drives FX conversion for non-EUR-quoted tickers (e.g. `HYPE32196-USD`). |
| Transaction | `transactions` | Buy/Sell/Dividend/Split records. `Broker` (string, default `"Trade Republic"`) scopes FIFO per broker. |
| AllocationStrategy | `allocation_strategies` | Target allocation % of the total portfolio per security per user. Source of truth for targets. Managed via `/api/v1/allocations`; `MarketPriceRepository` also reads it to pick which securities get prices. |
| MarketPrice | `market_prices` | Cached market prices. FK to Security. Updated by Worker. |
| CashBalance | `cash_balances` | User cash holdings per broker. PK = `(UserId, Broker)`. |
| PortfolioSnapshot | `portfolio_snapshots` | Hourly portfolio value snapshots (history). |
| RecurringSchedule | `recurring_schedules` | Recurring contribution plan. Table only — no code reads or writes it yet. |
| RefreshToken | `refresh_tokens` | JWT refresh tokens with expiration and revocation. |
| InvestorProfile | `investor_profiles` | Investor profile (risk tolerance, facts, philosophy) as markdown. PK = UserId (one per user). Built via MCP interview (`get_profiling_guide` → `save_profile`), not a fixed questionnaire. |
| ExternalWallet | `external_wallets` | Self-custody wallet address + chain (Ethereum/Bitcoin/Solana), many per user. Phase 1: balance-only value, no ledger. |

---

## Entity Relationships

```
User (1) ──> (N) Transaction
User (1) ──> (N) AllocationStrategy
User (1) ──> (N) CashBalance  (one row per broker)
User (1) ──> (1) InvestorProfile
User (1) ──> (N) ExternalWallet
User (1) ──> (N) RefreshToken
User (1) ──> (N) PortfolioSnapshot
User (1) ──> (N) RecurringSchedule

Security (1) ──> (N) Transaction
Security (1) ──> (N) AllocationStrategy
Security (1) ──> (1) MarketPrice
Security (1) ──> (N) RecurringSchedule
```

---

## Decimal Precision Rules

| Property | Precision | Scale | Rationale |
|----------|-----------|-------|-----------|
| SharesQuantity | 18 | 8 | Fractional shares (crypto, ETFs) |
| SharePrice, Fees, Tax | 18 | 4 | Standard financial precision |
| MarketPrice.Price | 18 | 4 | Market price precision |
| MarketCap | 20 | 2 | Very large numbers (trillions) |
| TargetPercentage | 8 | 4 | Allocation percentages |
| UnrealizedPnLPercentage | 8 | 4 | P&L percentages |

**These are a contract with the database schema — do not change without a migration.**

---

## Unique Constraints

| Entity | Constraint |
|--------|-----------|
| Security | `Ticker` — unique index |
| AllocationStrategy | `(UserId, SecurityId)` — unique composite index |
| MarketPrice | `SecurityId` — unique (one price per security) |
| CashBalance | `(UserId, Broker)` — primary key |
| InvestorProfile | `UserId` — primary key |
| Transaction | `(UserId, ImportFingerprint)` — unique partial index (where `ImportFingerprint IS NOT NULL`); dedupes import re-runs (`ImportSource` = `TradeRepublic` or `RevolutX`) |
| ExternalWallet | `(UserId, Address, Chain)` — unique composite index |

---

## Computed Properties (NotMapped)

### Transaction.TotalAmount

| Type | Formula | Tax used? |
|------|---------|-----------|
| Buy | `(Shares × Price) + Fees` | **NO** |
| Sell | `(Shares × Price) - Fees` | **NO** |
| Dividend | `(Shares × Price) - Tax` | **YES** — reduces gross to net income |
| Split | `0` | NO (no money changes hands) |

**⚠️ Tax is NEVER included in Buy cost basis or Sell proceeds. Only Dividend.**

### Transaction.Amount (NotMapped)
`Amount = SharesQuantity × SharePrice`

### RefreshToken (NotMapped)
- `IsExpired` = `DateTime.UtcNow >= ExpiresAt`
- `IsActive` = `!IsRevoked && !IsExpired`

---

## SecurityType Enum

`Stock=1, ETF=2, MutualFund=3, Bond=4, Crypto=5, REIT=6, Options=7, Commodity=8, Cash=9`

---

## CashUpdateSource Enum

`Manual, Transaction`

---

## SupportedBrokers

Code allow-list (`Features/Investments/Shared/SupportedBrokers.cs`), not a table — closed set of 2 values: `"Trade Republic"`, `"Revolut X"`. `CashBalanceService` throws `ArgumentException` on an unknown broker.

---

## Table Naming

All tables use `snake_case`: `users`, `securities`, `transactions`, `allocation_strategies`, `market_prices`, `cash_balances`, `portfolio_snapshots`, `recurring_schedules`, `refresh_tokens`.

---

## Migration Rules (CRITICAL — production is irreversible)

- **NEVER** drop a column in a single migration → add new → backfill → verify → drop in separate migration
- **NEVER** rename a column in a single migration → add new → backfill → update code → drop old
- **NEVER** change column types without explicit casting
- **ALWAYS** add new columns as nullable first, then backfill, then add NOT NULL constraint if needed
- **ALWAYS** run `dotnet ef migrations script` and inspect SQL before applying
- **ALWAYS** test migrations against local PostgreSQL before committing
- **ALWAYS** implement `Down()` method (reversible migrations)
- **NEVER** modify migrations already applied to production

### Migration Workflow

```
1. Make entity changes in code
2. dotnet ef migrations add MigrationName
3. dotnet ef migrations script   ← inspect SQL
4. dotnet ef database update     ← test locally
5. Verify data integrity
6. Commit migration file
7. Apply to the database manually (`dotnet ef database update`) — migrations are NOT applied on startup
```

---

## Database Provider

PostgreSQL via Npgsql. Retry on failure: 3 retries, 5-second max delay.

---

## Repository Inventory

| Interface | Entity | Key Operations |
|-----------|--------|---------------|
| `IUserRepository` | User | GetUser, GetUserByEmail, GetUserByUsername, GetUserByEmailOrUsername, CreateUser, UpdateUser |
| `ITransactionRepository` | Transaction | Add, GetAll, GetAllByUser, **GetOpenPositionsByUser**, GetDividendTransactionsByUser, GetBuyAndSellTransactionsByUserAndSecurity, GetById, Update, UpdateBulk, Delete, GetDistinctUserIdsWithUnbackfilledSells, GetExistingImportFingerprintsAsync |
| `ISecurityRepository` | Security | GetByTicker, GetByTickers, GetByIds, GetByIsin, GetAllByIsin, GetAll, AddOrUpdate, Delete |
| `IMarketPriceRepository` | MarketPrice | GetByTicker, GetByTickers, UpsertMarketPrice, MarkSecurityAsNotFound, GetSecuritiesNeedingUpdate |
| `ICashBalanceRepository` | CashBalance | GetByUserId(userId, broker), AddOrUpdate |
| `IPortfolioSnapshotRepository` | PortfolioSnapshot | AddSnapshot, GetSnapshotsByUser, GetLatestSnapshot, GetUserIdsWithPortfolios |
| `IRefreshTokenRepository` | RefreshToken | GetByToken, Add, Update, RevokeAllUserTokens |
| `IAllocationStrategyRepository` | AllocationStrategy | GetByUserId (includes Security), ReplaceForUser (update matching, add new, remove missing) |
| `IInvestorProfileRepository` | InvestorProfile | GetByUserIdAsync, AddOrUpdateAsync |
| `IExternalWalletRepository` | ExternalWallet | GetActiveByUserIdAsync, AddAsync |

`RecurringSchedule` has no repository yet.

### GetOpenPositionsByUser

Returns only transactions for securities where the user still holds shares.

**Definition**: Open position = security where `SUM(Buy shares) - SUM(Sell shares) > 0` for a given user.

Used by portfolio calculation to exclude fully-sold positions.

---

## Adding a New Entity — Checklist

1. Create model class in `Shared/Data/Models/`
2. Create Fluent API configuration in `Shared/Data/Configurations/`
3. Add `DbSet<T>` to `BabylonDbContext`
4. Create migration: `dotnet ef migrations add MigrationName`
5. Create `I{Entity}Repository` + `{Entity}Repository` in `Shared/Repositories/`
6. Register repository in DI as Scoped
