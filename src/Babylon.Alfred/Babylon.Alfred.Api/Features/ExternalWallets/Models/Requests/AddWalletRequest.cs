using Babylon.Alfred.Api.Shared.Data.Models;

namespace Babylon.Alfred.Api.Features.ExternalWallets.Models.Requests;

public class AddWalletRequest
{
    public string Address { get; set; } = null!;
    public Chain Chain { get; set; }
    public string Label { get; set; } = null!;
}
