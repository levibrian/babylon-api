using Babylon.Alfred.Api.Shared.Data.Models;

namespace Babylon.Alfred.Api.Infrastructure.Wallets;

public interface IChainBalanceClient
{
    Chain Chain { get; }
    Task<decimal> GetBalanceAsync(string address);
}
