using Babylon.Alfred.Api.Shared.Data;
using Babylon.Alfred.Api.Shared.Data.Models;
using Microsoft.EntityFrameworkCore;

namespace Babylon.Alfred.Api.Shared.Repositories;

public class ExternalWalletRepository(BabylonDbContext context) : IExternalWalletRepository
{
    public async Task<List<ExternalWallet>> GetActiveByUserIdAsync(Guid userId)
    {
        return await context.ExternalWallets
            .Where(w => w.UserId == userId && w.IsActive)
            .ToListAsync();
    }

    public async Task<ExternalWallet> AddAsync(ExternalWallet wallet)
    {
        await context.ExternalWallets.AddAsync(wallet);
        await context.SaveChangesAsync();
        return wallet;
    }
}
