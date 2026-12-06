using Babylon.Alfred.Api.Shared.Data.Models;

namespace Babylon.Alfred.Api.Shared.Repositories;

public interface IExternalWalletRepository
{
    Task<List<ExternalWallet>> GetActiveByUserIdAsync(Guid userId);
    Task<ExternalWallet> AddAsync(ExternalWallet wallet);
}
