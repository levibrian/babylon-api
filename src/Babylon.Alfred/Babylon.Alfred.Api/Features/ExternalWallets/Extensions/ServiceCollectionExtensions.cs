using Babylon.Alfred.Api.Features.ExternalWallets.Services;
using Babylon.Alfred.Api.Infrastructure.CryptoPrices;
using Babylon.Alfred.Api.Infrastructure.Wallets;

namespace Babylon.Alfred.Api.Features.ExternalWallets.Extensions;

public static class ServiceCollectionExtensions
{
    public static void RegisterExternalWalletServices(this IServiceCollection services)
    {
        services.AddScoped<IExternalWalletService, ExternalWalletService>();

        services.AddHttpClient<IChainBalanceClient, EthereumRpcBalanceClient>();
        services.AddHttpClient<IChainBalanceClient, BlockstreamBalanceClient>();
        services.AddHttpClient<IChainBalanceClient, SolanaRpcBalanceClient>();
        services.AddHttpClient<ICryptoPriceClient, YahooCryptoPriceClient>();
    }
}
