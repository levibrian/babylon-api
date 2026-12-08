using Babylon.Alfred.Api.Features.Investments.Shared;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Api.Shared.Repositories;

namespace Babylon.Alfred.Api.Features.Investments.Services;

public class CashBalanceService(ICashBalanceRepository repository) : ICashBalanceService
{
    public async Task<decimal> GetBalanceAsync(Guid userId, string broker = SupportedBrokers.TradeRepublic)
    {
        var cashBalance = await repository.GetByUserIdAsync(userId, broker);
        return cashBalance?.Amount ?? 0m;
    }

    public async Task UpdateManualBalanceAsync(Guid userId, decimal newAmount, string broker = SupportedBrokers.TradeRepublic)
    {
        if (newAmount < 0)
        {
            throw new ArgumentException("Cash balance cannot be negative", nameof(newAmount));
        }

        if (!SupportedBrokers.IsValid(broker))
        {
            throw new ArgumentException($"Unsupported broker: {broker}", nameof(broker));
        }

        await UpdateBalanceInternalAsync(userId, newAmount, CashUpdateSource.Manual, broker);
    }

    public async Task ProcessTransactionAsync(Guid userId, TransactionType type, decimal amount, string broker = SupportedBrokers.TradeRepublic)
    {
        var currentBalance = await GetBalanceAsync(userId, broker);
        var newBalance = type switch
        {
            TransactionType.Buy => Math.Max(0, currentBalance - amount),
            TransactionType.Sell => currentBalance + amount,
            TransactionType.Dividend => currentBalance + amount,
            _ => currentBalance
        };

        if (newBalance != currentBalance)
        {
            await UpdateBalanceInternalAsync(userId, newBalance, CashUpdateSource.Transaction, broker);
        }
    }

    public async Task RevertTransactionAsync(Guid userId, TransactionType type, decimal amount, string broker = SupportedBrokers.TradeRepublic)
    {
        var currentBalance = await GetBalanceAsync(userId, broker);
        var newBalance = type switch
        {
            TransactionType.Buy => currentBalance + amount,
            TransactionType.Sell => Math.Max(0, currentBalance - amount),
            TransactionType.Dividend => Math.Max(0, currentBalance - amount),
            _ => currentBalance
        };

        if (newBalance != currentBalance)
        {
            await UpdateBalanceInternalAsync(userId, newBalance, CashUpdateSource.Transaction, broker);
        }
    }

    private async Task UpdateBalanceInternalAsync(Guid userId, decimal amount, CashUpdateSource source, string broker)
    {
        var cashBalance = new CashBalance
        {
            UserId = userId,
            Broker = broker,
            Amount = amount,
            LastUpdatedAt = DateTime.UtcNow,
            LastUpdatedSource = source
        };

        await repository.AddOrUpdateAsync(cashBalance);
    }
}
