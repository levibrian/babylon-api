# Ideas — parking lot

Not in scope. To build any of these, change the north star first.

- **Analyzers** (Risk/Income/Efficiency/Trend)
- **Telegram bot** (scaffolded stub)
- **Trade Republic live sync**: spec removed from the tree; recover with `git show f548249:src/Babylon.Alfred/Babylon.Alfred.Api/Features/BrokerIntegration/CLAUDE.MD`
- **DB migration AWS RDS → Fly Postgres**: spike; target config in `fly.db.prod.toml`. Includes hardening: rotated secrets via `fly secrets`, private networking, encryption at rest.
- **Smart / timed rebalancing**: lives in `babylon-app`, beyond € buy/sell per position
- **Buy-only rebalancing via next contribution**
- **Publish the MCP / babylon as a product** (bebabylon). Note: profiling that leads to a recommended strategy is a MiFID II suitability assessment, i.e. regulated advice, once offered to others.
- **babylon-app frontend**
- **Two-level targets (buckets)**: bucket % per asset type (`SecurityType`), then % per security within the bucket. Bucket = asset type, not platform. Target model (stored vs derived buckets) undecided.
- **Split `Security` → `Security` (ISIN-level, base instrument) + `Listing` (ticker-level: exchange, quote currency)**: today `Security` is really "listing" already (unique by `Ticker`, `Isin` non-unique on purpose for multi-listing). Surfaced during Revolut X import (`revolut-x-import.md`) when HYPE needed a `QuoteCurrency` — parked as a one-column addition to `Security` instead. Revisit as part of the future multi-currency feature, which will need this distinction properly (transaction currency ≠ quote currency ≠ base instrument). Don't build until then — no real case today of the same ISIN held under two listings at once.
