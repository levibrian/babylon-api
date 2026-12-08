using Babylon.Alfred.Api.Shared.Data.Models;

namespace Babylon.Alfred.Api.Shared.Repositories;

public interface ICashBalanceRepository
{
    Task<CashBalance?> GetByUserIdAsync(Guid userId, string broker);
    Task<CashBalance> AddOrUpdateAsync(CashBalance cashBalance);
}
