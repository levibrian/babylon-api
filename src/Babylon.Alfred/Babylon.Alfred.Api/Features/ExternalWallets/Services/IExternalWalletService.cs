using Babylon.Alfred.Api.Features.ExternalWallets.Models.Responses;
using Babylon.Alfred.Api.Shared.Data.Models;

namespace Babylon.Alfred.Api.Features.ExternalWallets.Services;

public interface IExternalWalletService
{
    Task AddWalletAsync(Guid userId, string address, Chain chain, string label);
    Task<List<WalletValueDto>> GetWalletValuesAsync(Guid userId);
}
