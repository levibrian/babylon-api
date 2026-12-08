using Babylon.Alfred.Api.Features.Investments.Shared;
using Babylon.Alfred.Api.Shared.Data.Models;

namespace Babylon.Alfred.Api.Features.Investments.Services;

public interface ICashBalanceService
{
    Task<decimal> GetBalanceAsync(Guid userId, string broker = SupportedBrokers.TradeRepublic);
    Task UpdateManualBalanceAsync(Guid userId, decimal newAmount, string broker = SupportedBrokers.TradeRepublic);
    Task ProcessTransactionAsync(Guid userId, TransactionType type, decimal amount, string broker = SupportedBrokers.TradeRepublic);
    Task RevertTransactionAsync(Guid userId, TransactionType type, decimal amount, string broker = SupportedBrokers.TradeRepublic);
}
