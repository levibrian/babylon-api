namespace Babylon.Alfred.Api.Features.Investments.Models.Responses.Portfolios;

public class PortfolioResponse
{
    public List<PortfolioPositionDto> Positions { get; set; } = [];

    /// <summary>
    /// Sum of CashByBroker across every broker.
    /// </summary>
    public decimal CashAmount { get; set; }

    /// <summary>
    /// Cash balance per broker (Trade Republic, Revolut X, ...). CashAmount is their sum.
    /// </summary>
    public List<CashByBrokerDto> CashByBroker { get; set; } = [];

    /// <summary>
    /// Total cost basis (sum of all purchases).
    /// </summary>
    public decimal TotalInvested { get; set; }

    /// <summary>
    /// Total current market value (sum of all position values).
    /// </summary>
    public decimal? TotalMarketValue { get; set; }

    /// <summary>
    /// Total unrealized P&L (TotalMarketValue - TotalInvested).
    /// </summary>
    public decimal? TotalUnrealizedPnL { get; set; }

    /// <summary>
    /// Total unrealized P&L percentage.
    /// </summary>
    public decimal? TotalUnrealizedPnLPercentage { get; set; }

    /// <summary>
    /// Portion of TotalMarketValue contributed by self-custody wallets (merged into their matching position).
    /// </summary>
    public decimal WalletsMarketValue { get; set; }

    /// <summary>
    /// TotalMarketValue + CashAmount. The denominator behind every position's CurrentAllocationPercentage.
    /// </summary>
    public decimal AllocationBase { get; set; }

    /// <summary>
    /// True if at least one wallet's balance couldn't be fetched — positions are still correct, just missing that wallet's contribution.
    /// </summary>
    public bool Partial { get; set; }

    /// <summary>
    /// Human-readable reason per wallet that couldn't be fetched. Empty when Partial is false.
    /// </summary>
    public List<string> PartialReasons { get; set; } = [];
}
