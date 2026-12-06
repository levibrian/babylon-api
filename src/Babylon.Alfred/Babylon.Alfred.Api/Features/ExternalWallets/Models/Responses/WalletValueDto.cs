namespace Babylon.Alfred.Api.Features.ExternalWallets.Models.Responses;

public enum WalletValueStatus
{
    Available,
    Unavailable
}

public class WalletValueDto
{
    public string Ticker { get; set; } = null!;
    public string Address { get; set; } = null!;
    public string Label { get; set; } = null!;
    public decimal Balance { get; set; }
    public decimal Price { get; set; }
    public decimal MarketValue { get; set; }
    public WalletValueStatus Status { get; set; }
    public string? Reason { get; set; }
}
