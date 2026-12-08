using Babylon.Alfred.Api.Features.Investments.Models.Responses.Portfolios;
using Babylon.Alfred.Api.Features.Investments.Shared;
using Babylon.Alfred.Api.Infrastructure.CryptoPrices;
using Babylon.Alfred.Api.Infrastructure.Fx;
using Babylon.Alfred.Api.Infrastructure.Wallets;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Api.Shared.Repositories;

namespace Babylon.Alfred.Api.Features.Investments.Services;

public class PortfolioService(
    ITransactionRepository transactionRepository,
    ISecurityRepository securityRepository,
    IMarketPriceService marketPriceService,
    ICashBalanceService cashBalanceService,
    IAllocationStrategyRepository allocationStrategyRepository,
    IExternalWalletRepository externalWalletRepository,
    ICryptoPriceClient cryptoPriceClient,
    IEnumerable<IChainBalanceClient> chainBalanceClients,
    IFxRateClient fxRateClient) : IPortfolioService
{
    // Mirrors ExternalWalletService's chain->ticker map. Kept separate (not a shared dependency)
    // because Features must not depend on each other — only Shared/Infrastructure primitives are shared here.
    private static readonly Dictionary<Chain, string> TickerByChain = new()
    {
        [Chain.Ethereum] = "ETH",
        [Chain.Bitcoin] = "BTC",
        [Chain.Solana] = "SOL"
    };

    private sealed record WalletAggregation(
        Dictionary<Guid, decimal> SharesBySecurityId,
        Dictionary<Guid, decimal> MarketValueBySecurityId,
        bool Partial,
        List<string> PartialReasons)
    {
        public static readonly WalletAggregation Empty = new([], [], false, []);
    }

    public async Task<PortfolioResponse> GetPortfolio(Guid userId)
    {
        var effectiveUserId = userId; // No fallback
        var cashByBroker = new List<CashByBrokerDto>();
        foreach (var broker in SupportedBrokers.All)
        {
            var amount = await cashBalanceService.GetBalanceAsync(effectiveUserId, broker);
            cashByBroker.Add(new CashByBrokerDto { Broker = broker, Amount = amount });
        }
        var cashAmount = cashByBroker.Sum(c => c.Amount);

        // Get Buy transactions to determine which securities have open positions
        var buyTransactions = (await transactionRepository.GetOpenPositionsByUser(effectiveUserId)).ToList();
        var targetsBySecurityId = (await allocationStrategyRepository.GetByUserIdAsync(effectiveUserId))
            .ToDictionary(a => a.SecurityId, a => a.TargetPercentage);
        var walletAggregation = await GetWalletAggregationAsync(effectiveUserId);

        var positions = new List<PortfolioPositionDto>();
        decimal totalInvested = 0;
        decimal totalAssetsValue = 0;

        if (buyTransactions.Count > 0 || targetsBySecurityId.Count > 0 || walletAggregation.SharesBySecurityId.Count > 0)
        {
            // Get SecurityIds that have open positions
            var securityIdsWithPositions = buyTransactions.Select(t => t.SecurityId).Distinct().ToList();

            // Get ALL transactions (Buy, Sell, Dividend) for securities with open positions
            var allTransactions = (await transactionRepository.GetAllByUser(effectiveUserId))
                .Where(t => securityIdsWithPositions.Contains(t.SecurityId))
                .ToList();

            // Group by SecurityId instead of Ticker
            var transactionsBySecurityId = allTransactions
                .GroupBy(t => t.SecurityId)
                .ToDictionary(g => g.Key, g => g.ToList());

            // Targeted securities and wallet-held securities with no transactions at all still need
            // a (empty) group, so they survive into positionData as a position (buy recommendation,
            // or a wallet-only holding).
            foreach (var targetedSecurityId in targetsBySecurityId.Keys)
            {
                transactionsBySecurityId.TryAdd(targetedSecurityId, new List<Transaction>());
            }
            foreach (var walletSecurityId in walletAggregation.SharesBySecurityId.Keys)
            {
                transactionsBySecurityId.TryAdd(walletSecurityId, new List<Transaction>());
            }

            positions = await CreatePositionsAsync(transactionsBySecurityId, targetsBySecurityId, cashAmount, walletAggregation);

            // Order by total invested (descending), so largest positions appear first
            positions = positions
                .OrderByDescending(p => p.CurrentMarketValue ?? p.TotalInvested)
                .ToList();

            totalInvested = positions.Sum(p => p.TotalInvested);
            totalAssetsValue = positions.Sum(p => p.CurrentMarketValue ?? p.TotalInvested);
        }

        var totalValue = totalAssetsValue;
        var walletsMarketValue = walletAggregation.MarketValueBySecurityId.Values.Sum();

        // Unrealized P&L is broker-only: wallets have no cost basis, so their value must not
        // appear as a phantom gain. Back it out of the wallet-inclusive totalAssetsValue.
        var brokerOnlyAssetsValue = totalAssetsValue - walletsMarketValue;
        decimal? totalUnrealizedPnL = null;
        decimal? totalUnrealizedPnLPercentage = null;

        if (brokerOnlyAssetsValue > 0 && totalInvested > 0)
        {
            totalUnrealizedPnL = Math.Round(brokerOnlyAssetsValue - totalInvested, 2);
            totalUnrealizedPnLPercentage = Math.Round((totalUnrealizedPnL.Value / totalInvested) * 100, 2);
        }

        return new PortfolioResponse
        {
            Positions = positions,
            CashAmount = cashAmount,
            CashByBroker = cashByBroker,
            TotalInvested = totalInvested,
            TotalMarketValue = totalValue > 0 ? totalValue : null,
            TotalUnrealizedPnL = totalUnrealizedPnL,
            TotalUnrealizedPnLPercentage = totalUnrealizedPnLPercentage,
            WalletsMarketValue = walletsMarketValue,
            AllocationBase = totalValue + cashAmount,
            Partial = walletAggregation.Partial,
            PartialReasons = walletAggregation.PartialReasons
        };
    }

    /// <summary>
    /// Fetches the user's self-custody wallet balances (live chain balance x live price, same as
    /// get_wallet_value) and maps each one onto its matching Security (e.g. wallet "BTC" -> "BTC-EUR"),
    /// so wallet holdings can be merged into the matching position instead of being invisible to
    /// rebalancing. Wallets whose mapped ticker has no Security row yet are skipped (call add_security first).
    /// </summary>
    private async Task<WalletAggregation> GetWalletAggregationAsync(Guid userId)
    {
        var wallets = await externalWalletRepository.GetActiveByUserIdAsync(userId);
        if (wallets.Count == 0)
        {
            return WalletAggregation.Empty;
        }

        var available = new Dictionary<string, (decimal Balance, decimal MarketValue)>();
        var partialReasons = new List<string>();

        foreach (var wallet in wallets)
        {
            var ticker = TickerByChain[wallet.Chain];
            var mappedTicker = $"{ticker}-EUR";
            var client = chainBalanceClients.First(c => c.Chain == wallet.Chain);

            try
            {
                var balance = await client.GetBalanceAsync(wallet.Address);
                var price = await cryptoPriceClient.GetPriceAsync(ticker) ?? 0m;
                var marketValue = balance * price;

                var existing = available.GetValueOrDefault(mappedTicker);
                available[mappedTicker] = (existing.Balance + balance, existing.MarketValue + marketValue);
            }
            catch (Exception ex)
            {
                partialReasons.Add($"{wallet.Label} ({ticker}): {ex.Message}");
            }
        }

        var securitiesByTicker = available.Count > 0
            ? await securityRepository.GetByTickersAsync(available.Keys)
            : new Dictionary<string, Security>();

        var sharesBySecurityId = new Dictionary<Guid, decimal>();
        var marketValueBySecurityId = new Dictionary<Guid, decimal>();

        foreach (var (ticker, (balance, marketValue)) in available)
        {
            if (securitiesByTicker.TryGetValue(ticker, out var security))
            {
                sharesBySecurityId[security.Id] = balance;
                marketValueBySecurityId[security.Id] = marketValue;
            }
        }

        return new WalletAggregation(sharesBySecurityId, marketValueBySecurityId, partialReasons.Count > 0, partialReasons);
    }

    /// <summary>
    /// Creates position DTOs from transactions grouped by security.
    /// Fetches all securities and market prices, then processes everything in memory.
    /// </summary>
    private async Task<List<PortfolioPositionDto>> CreatePositionsAsync(
        Dictionary<Guid, List<Transaction>> transactionsBySecurityId,
        Dictionary<Guid, decimal> targetsBySecurityId,
        decimal cashAmount,
        WalletAggregation walletAggregation)
    {
        // Fetch all securities by SecurityId
        var securityIds = transactionsBySecurityId.Keys.ToList();
        var securities = await securityRepository.GetByIdsAsync(securityIds);
        var securitiesLookup = securities.ToDictionary(s => s.Id, s => s);

        // Get tickers for market price lookup
        var tickers = securities.Select(s => s.Ticker).ToList();
        var marketPrices = await marketPriceService.GetCurrentPricesAsync(tickers);

        // Securities whose price provider doesn't quote them in EUR (e.g. HYPE, priced in USD on
        // Yahoo) need their price converted. One FX lookup per distinct quote currency involved.
        var fxRatesToEur = new Dictionary<string, decimal>();
        var quoteCurrencies = securities
            .Where(s => !string.IsNullOrEmpty(s.QuoteCurrency) && s.QuoteCurrency != "EUR")
            .Select(s => s.QuoteCurrency!)
            .Distinct();
        foreach (var quoteCurrency in quoteCurrencies)
        {
            var rate = await fxRateClient.GetRateAsync(quoteCurrency, "EUR");
            if (rate.HasValue)
            {
                fxRatesToEur[quoteCurrency] = rate.Value;
            }
        }

        // First pass: calculate metrics and market value for each position
        var positionData = transactionsBySecurityId.Select(group =>
        {
            var security = securitiesLookup.GetValueOrDefault(group.Key);
            var ticker = security?.Ticker ?? string.Empty;
            var rawPrice = marketPrices.GetValueOrDefault(ticker, 0);
            var currentPrice = rawPrice;
            if (!string.IsNullOrEmpty(security?.QuoteCurrency) && security.QuoteCurrency != "EUR")
            {
                // Rate unavailable (FX outage) -> treat as no price data, same as an unknown ticker,
                // rather than silently showing a USD number as if it were EUR.
                currentPrice = fxRatesToEur.TryGetValue(security.QuoteCurrency, out var rate) ? rawPrice * rate : 0m;
            }

            // Each broker's shares are a physically separate holding — a Revolut X sell can
            // never consume a Trade Republic lot — so FIFO runs per broker, not on the combined list.
            var brokerBreakdown = group.Value
                .GroupBy(t => t.Broker)
                .Select(brokerGroup =>
                {
                    var fifo = PortfolioCalculator.Calculate(MapToTransactionDtos(brokerGroup.ToList()));
                    return new PositionBrokerBreakdownDto
                    {
                        Broker = brokerGroup.Key,
                        Shares = fifo.TotalShares,
                        Invested = fifo.CostBasis,
                        MarketValue = fifo.TotalShares * currentPrice
                    };
                })
                .Where(b => b.Shares > 0)
                .ToList();

            var brokerShares = brokerBreakdown.Sum(b => b.Shares);
            var totalInvested = brokerBreakdown.Sum(b => b.Invested);
            var brokerMarketValue = brokerBreakdown.Sum(b => b.MarketValue);
            var averageSharePrice = brokerShares > 0 ? totalInvested / brokerShares : 0m;

            var walletShares = walletAggregation.SharesBySecurityId.GetValueOrDefault(group.Key, 0m);
            var walletMarketValue = walletAggregation.MarketValueBySecurityId.GetValueOrDefault(group.Key, 0m);

            return new
            {
                SecurityId = group.Key,
                Security = security,
                Ticker = ticker,
                Brokers = brokerBreakdown,
                TotalShares = brokerShares + walletShares,
                AverageSharePrice = averageSharePrice,
                TotalInvested = totalInvested,
                // Combined (broker + wallet) value, used for display and allocation %.
                CurrentMarketValue = brokerMarketValue + walletMarketValue,
                // Broker-only value, used for P&L — wallets have no cost basis to compare against.
                BrokerMarketValue = brokerMarketValue
            };
        })
        // Keep positions with open shares, plus targeted-but-unheld securities (buy recommendation)
        .Where(p => p.TotalShares > 0 || targetsBySecurityId.ContainsKey(p.SecurityId))
        .ToList();

        // Calculate total portfolio values
        // Use Market Value if available, otherwise fallback to Invested for each position to get the most accurate "real value"
        var totalAssetsValue = positionData.Sum(p => p.CurrentMarketValue > 0 ? p.CurrentMarketValue : p.TotalInvested);
        var totalPortfolioValue = totalAssetsValue + cashAmount;

        // Second pass: create final DTOs with allocation data
        return positionData.Select(p =>
        {
            // Use current market value for allocation if it exists, otherwise use total invested (cost basis)
            var positionBaseValue = p.CurrentMarketValue > 0 ? p.CurrentMarketValue : p.TotalInvested;

            // Calculate allocation using "real value" (market value) instead of cost basis
            var currentAllocation = totalPortfolioValue > 0
                ? PortfolioCalculator.CalculateCurrentAllocationPercentage(positionBaseValue, totalPortfolioValue)
                : 0m;
            var roundedCurrentAllocation = Math.Round(currentAllocation, 2, MidpointRounding.ToEven);

            decimal? target = null;
            decimal? deviation = null;
            decimal? rebalancingAmount = null;
            RebalancingStatus? rebalancingStatus = null;

            if (totalPortfolioValue > 0 && targetsBySecurityId.TryGetValue(p.SecurityId, out var targetPercentage))
            {
                target = targetPercentage;
                deviation = roundedCurrentAllocation - targetPercentage;
                rebalancingAmount = Math.Round(
                    PortfolioCalculator.CalculateRebalancingAmount(positionBaseValue, targetPercentage, totalPortfolioValue),
                    2,
                    MidpointRounding.ToEven);
                rebalancingStatus = PortfolioCalculator.DetermineRebalancingStatus(roundedCurrentAllocation, targetPercentage);
            }

            // Calculate P&L
            decimal? unrealizedPnL = null;
            decimal? unrealizedPnLPercentage = null;

            if (p.BrokerMarketValue > 0 && p.TotalInvested > 0)
            {
                unrealizedPnL = p.BrokerMarketValue - p.TotalInvested;
                unrealizedPnLPercentage = (unrealizedPnL / p.TotalInvested) * 100;
            }

            return new PortfolioPositionDto
            {
                Ticker = p.Ticker,
                SecurityName = p.Security?.SecurityName ?? p.Ticker,
                SecurityType = p.Security?.SecurityType ?? SecurityType.Stock,
                TotalInvested = p.TotalInvested,
                TotalShares = p.TotalShares,
                AverageSharePrice = p.AverageSharePrice,
                Brokers = p.Brokers,
                Sector = p.Security?.Sector,
                Industry = p.Security?.Industry,
                Geography = p.Security?.Geography,
                MarketCap = p.Security?.MarketCap,
                CurrentMarketValue = p.CurrentMarketValue > 0 ? p.CurrentMarketValue : null,
                UnrealizedPnL = unrealizedPnL.HasValue ? Math.Round(unrealizedPnL.Value, 2) : null,
                UnrealizedPnLPercentage = unrealizedPnLPercentage.HasValue ? Math.Round(unrealizedPnLPercentage.Value, 2) : null,
                CurrentAllocationPercentage = totalPortfolioValue > 0 ? roundedCurrentAllocation : null,
                TargetAllocationPercentage = target,
                AllocationDeviation = deviation,
                RebalancingAmount = rebalancingAmount,
                RebalancingStatus = rebalancingStatus
            };
        }).ToList();
    }

    /// <summary>
    /// Maps domain transactions to DTOs, ordered by date descending (newest first).
    /// </summary>
    private static List<PortfolioTransactionDto> MapToTransactionDtos(
        IEnumerable<Transaction> transactions)
    {
        return transactions
            .Select(t => new PortfolioTransactionDto
            {
                Id = t.Id,
                TransactionType = t.TransactionType,
                Date = t.Date,
                UpdatedAt = t.UpdatedAt,
                CreatedAt = t.CreatedAt,
                SharesQuantity = t.SharesQuantity,
                SharePrice = t.SharePrice,
                Fees = t.Fees,
                Tax = t.Tax,
                RealizedPnL = t.RealizedPnL,
                RealizedPnLPct = t.RealizedPnLPct
                // TotalAmount is computed, so we don't need to set it explicitly
            })
            .OrderByDescending(t => t.Date)
            .ThenByDescending(t => t.CreatedAt)
            .ToList();
    }

}
