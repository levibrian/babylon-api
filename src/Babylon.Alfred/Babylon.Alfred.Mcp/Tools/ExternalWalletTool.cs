using System.ComponentModel;
using System.Security.Claims;
using Babylon.Alfred.Api.Features.ExternalWallets.Models.Responses;
using Babylon.Alfred.Api.Features.ExternalWallets.Services;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Api.Shared.Extensions;
using ModelContextProtocol.Server;

namespace Babylon.Alfred.Mcp.Tools;

[McpServerToolType]
public class ExternalWalletTool
{
    [McpServerTool(Name = "add_wallet")]
    [Description("Adds a self-custody wallet (address + chain) for the signed-in Babylon user.")]
    public static Task AddWallet(ClaimsPrincipal? user, IExternalWalletService externalWalletService, string address, Chain chain, string label)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            throw new UnauthorizedAccessException("Not authenticated");
        }

        return externalWalletService.AddWalletAsync(user.GetUserId(), address, chain, label);
    }

    [McpServerTool(Name = "get_wallet_value")]
    [Description("Returns the current market value (on-chain balance × live price) for each of the signed-in user's active self-custody wallets.")]
    public static Task<List<WalletValueDto>> GetWalletValue(ClaimsPrincipal? user, IExternalWalletService externalWalletService)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            throw new UnauthorizedAccessException("Not authenticated");
        }

        return externalWalletService.GetWalletValuesAsync(user.GetUserId());
    }
}
