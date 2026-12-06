namespace Babylon.Alfred.Api.Shared.Data.Models;

public enum Chain
{
    Ethereum = 1,
    Bitcoin = 2,
    Solana = 3
}

public class ExternalWallet
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Address { get; set; } = null!;
    public Chain Chain { get; set; }
    public string Label { get; set; } = null!;
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }

    // Navigation property
    public User User { get; set; } = null!;
}
