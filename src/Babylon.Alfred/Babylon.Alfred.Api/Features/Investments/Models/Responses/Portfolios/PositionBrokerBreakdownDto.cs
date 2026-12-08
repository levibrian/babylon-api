namespace Babylon.Alfred.Api.Features.Investments.Models.Responses.Portfolios;

public class PositionBrokerBreakdownDto
{
    public string Broker { get; set; } = string.Empty;
    public decimal Shares { get; set; }
    public decimal Invested { get; set; }
    public decimal MarketValue { get; set; }
}
