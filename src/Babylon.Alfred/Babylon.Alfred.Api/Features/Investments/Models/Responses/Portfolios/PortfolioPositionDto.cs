using Babylon.Alfred.Api.Shared.Data.Models;

namespace Babylon.Alfred.Api.Features.Investments.Models.Responses.Portfolios;

public class PortfolioPositionDto
{
    public string Ticker { get; set; } = string.Empty;
    public string SecurityName { get; set; } = string.Empty;
    public SecurityType SecurityType { get; set; }
    public decimal TotalInvested { get; set; }
    public decimal TotalShares { get; set; }
    public decimal AverageSharePrice { get; set; }

    /// <summary>
    /// Broker-sourced shares/invested/marketValue breakdown (Trade Republic, Revolut X, ...).
    /// Self-custody wallet holdings are not broken out here — see WalletsMarketValue on PortfolioResponse.
    /// </summary>
    public List<PositionBrokerBreakdownDto> Brokers { get; set; } = [];

    // Security metadata
    public string? Sector { get; set; }
    public string? Industry { get; set; }
    public string? Geography { get; set; }
    public decimal? MarketCap { get; set; }

    // Market value & P&L
    public decimal? CurrentMarketValue { get; set; } // Current position value in €
    public decimal? UnrealizedPnL { get; set; } // CurrentMarketValue - TotalInvested
    public decimal? UnrealizedPnLPercentage { get; set; } // (UnrealizedPnL / TotalInvested) * 100

    // Allocation properties
    public decimal? CurrentAllocationPercentage { get; set; }
    public decimal? TargetAllocationPercentage { get; set; }
    public decimal? AllocationDeviation { get; set; } // current - target
    public decimal? RebalancingAmount { get; set; } // € amount (positive = buy, negative = sell)
    public RebalancingStatus? RebalancingStatus { get; set; }
}

public enum RebalancingStatus
{
    Balanced,      // Within ±1% of target
    Overweight,    // >1% above target
    Underweight    // >1% below target
}
