using Babylon.Alfred.Api.Shared.Data;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Api.Shared.Repositories;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace Babylon.Alfred.Api.Tests.Shared.Repositories;

public class ExternalWalletRepositoryTests : IDisposable
{
    private readonly BabylonDbContext context;
    private readonly ExternalWalletRepository sut;

    public ExternalWalletRepositoryTests()
    {
        var options = new DbContextOptionsBuilder<BabylonDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        context = new BabylonDbContext(options);
        sut = new ExternalWalletRepository(context);
    }

    public void Dispose()
    {
        context.Database.EnsureDeleted();
        context.Dispose();
    }

    [Fact]
    public async Task GetActiveByUserIdAsync_ShouldReturnOnlyActiveWalletsForUser()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        await AddWalletAsync(userId, "0xabc", Chain.Ethereum, isActive: true);
        await AddWalletAsync(userId, "0xdef", Chain.Bitcoin, isActive: false);
        await AddWalletAsync(otherUserId, "0xghi", Chain.Solana, isActive: true);

        // Act
        var result = await sut.GetActiveByUserIdAsync(userId);

        // Assert
        result.Should().ContainSingle();
        result[0].Address.Should().Be("0xabc");
    }

    [Fact]
    public async Task AddAsync_ShouldPersistWallet()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = new ExternalWallet
        {
            UserId = userId,
            Address = "0xabc",
            Chain = Chain.Ethereum,
            Label = "MetaMask — ETH",
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        // Act
        await sut.AddAsync(wallet);

        // Assert
        var stored = await context.ExternalWallets.AsNoTracking().FirstOrDefaultAsync(w => w.UserId == userId);
        stored.Should().NotBeNull();
        stored!.Address.Should().Be("0xabc");
    }

    private async Task AddWalletAsync(Guid userId, string address, Chain chain, bool isActive)
    {
        context.ExternalWallets.Add(new ExternalWallet
        {
            UserId = userId,
            Address = address,
            Chain = chain,
            Label = address,
            IsActive = isActive,
            CreatedAt = DateTime.UtcNow
        });
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();
    }
}
