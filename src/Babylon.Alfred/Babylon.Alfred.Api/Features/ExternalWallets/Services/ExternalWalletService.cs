using Babylon.Alfred.Api.Features.ExternalWallets.Models.Responses;
using Babylon.Alfred.Api.Infrastructure.CryptoPrices;
using Babylon.Alfred.Api.Infrastructure.Wallets;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Api.Shared.Repositories;

namespace Babylon.Alfred.Api.Features.ExternalWallets.Services;

public class ExternalWalletService(
    IExternalWalletRepository walletRepository,
    ICryptoPriceClient cryptoPriceClient,
    IEnumerable<IChainBalanceClient> chainBalanceClients) : IExternalWalletService
{
    private static readonly Dictionary<Chain, string> TickersByChain = new()
    {
        [Chain.Ethereum] = "ETH",
        [Chain.Bitcoin] = "BTC",
        [Chain.Solana] = "SOL"
    };

    public Task AddWalletAsync(Guid userId, string address, Chain chain, string label)
    {
        return walletRepository.AddAsync(new ExternalWallet
        {
            UserId = userId,
            Address = address,
            Chain = chain,
            Label = label,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        });
    }

    public async Task<List<WalletValueDto>> GetWalletValuesAsync(Guid userId)
    {
        var wallets = await walletRepository.GetActiveByUserIdAsync(userId);
        var results = new List<WalletValueDto>();

        foreach (var wallet in wallets)
        {
            results.Add(await GetWalletValueAsync(wallet));
        }

        return results;
    }

    private async Task<WalletValueDto> GetWalletValueAsync(ExternalWallet wallet)
    {
        var ticker = TickersByChain[wallet.Chain];
        var client = chainBalanceClients.First(c => c.Chain == wallet.Chain);

        try
        {
            var balance = await client.GetBalanceAsync(wallet.Address);
            var price = await cryptoPriceClient.GetPriceAsync(ticker) ?? 0m;

            return new WalletValueDto
            {
                Ticker = ticker,
                Address = wallet.Address,
                Label = wallet.Label,
                Balance = balance,
                Price = price,
                MarketValue = balance * price,
                Status = WalletValueStatus.Available
            };
        }
        catch (Exception ex)
        {
            return new WalletValueDto
            {
                Ticker = ticker,
                Address = wallet.Address,
                Label = wallet.Label,
                Status = WalletValueStatus.Unavailable,
                Reason = ex.Message
            };
        }
    }
}
