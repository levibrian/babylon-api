using Babylon.Alfred.Api.Features.ExternalWallets.Models.Responses;
using Babylon.Alfred.Api.Features.ExternalWallets.Services;
using Babylon.Alfred.Api.Infrastructure.CryptoPrices;
using Babylon.Alfred.Api.Infrastructure.Wallets;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Api.Shared.Repositories;
using FluentAssertions;
using Moq;
using Moq.AutoMock;

namespace Babylon.Alfred.Api.Tests.Features.ExternalWallets.Services;

public class ExternalWalletServiceTests
{
    private readonly AutoMocker autoMocker = new();
    private readonly Mock<IChainBalanceClient> ethClient = new();
    private readonly Mock<IChainBalanceClient> btcClient = new();
    private readonly ExternalWalletService sut;

    public ExternalWalletServiceTests()
    {
        ethClient.Setup(c => c.Chain).Returns(Chain.Ethereum);
        btcClient.Setup(c => c.Chain).Returns(Chain.Bitcoin);

        autoMocker.Use<IEnumerable<IChainBalanceClient>>(new[] { ethClient.Object, btcClient.Object });

        sut = autoMocker.CreateInstance<ExternalWalletService>();
    }

    [Fact]
    public async Task AddWalletAsync_ShouldAddActiveWallet()
    {
        // Arrange
        var userId = Guid.NewGuid();

        // Act
        await sut.AddWalletAsync(userId, "0xabc", Chain.Ethereum, "MetaMask — ETH");

        // Assert
        autoMocker.GetMock<IExternalWalletRepository>().Verify(r => r.AddAsync(It.Is<ExternalWallet>(w =>
            w.UserId == userId &&
            w.Address == "0xabc" &&
            w.Chain == Chain.Ethereum &&
            w.Label == "MetaMask — ETH" &&
            w.IsActive)), Times.Once);
    }

    [Fact]
    public async Task GetWalletValuesAsync_ShouldReturnBalanceTimesPriceForEachActiveWallet()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = new ExternalWallet { UserId = userId, Address = "0xabc", Chain = Chain.Ethereum, Label = "ETH wallet", IsActive = true };
        autoMocker.GetMock<IExternalWalletRepository>().Setup(r => r.GetActiveByUserIdAsync(userId)).ReturnsAsync([wallet]);
        ethClient.Setup(c => c.GetBalanceAsync("0xabc")).ReturnsAsync(2m);
        autoMocker.GetMock<ICryptoPriceClient>().Setup(s => s.GetPriceAsync("ETH")).ReturnsAsync(3000m);

        // Act
        var result = await sut.GetWalletValuesAsync(userId);

        // Assert
        result.Should().ContainSingle();
        result[0].Ticker.Should().Be("ETH");
        result[0].Balance.Should().Be(2m);
        result[0].Price.Should().Be(3000m);
        result[0].MarketValue.Should().Be(6000m);
        result[0].Status.Should().Be(WalletValueStatus.Available);
    }

    [Fact]
    public async Task GetWalletValuesAsync_WhenChainClientFails_ShouldMarkThatWalletUnavailableAndContinue()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var failingWallet = new ExternalWallet { UserId = userId, Address = "0xabc", Chain = Chain.Ethereum, Label = "ETH wallet", IsActive = true };
        var workingWallet = new ExternalWallet { UserId = userId, Address = "bc1q", Chain = Chain.Bitcoin, Label = "BTC wallet", IsActive = true };
        autoMocker.GetMock<IExternalWalletRepository>().Setup(r => r.GetActiveByUserIdAsync(userId)).ReturnsAsync([failingWallet, workingWallet]);
        ethClient.Setup(c => c.GetBalanceAsync("0xabc")).ThrowsAsync(new HttpRequestException("rate limited"));
        btcClient.Setup(c => c.GetBalanceAsync("bc1q")).ReturnsAsync(1m);
        autoMocker.GetMock<ICryptoPriceClient>().Setup(s => s.GetPriceAsync("BTC")).ReturnsAsync(50000m);

        // Act
        var result = await sut.GetWalletValuesAsync(userId);

        // Assert
        result.Should().HaveCount(2);
        result.Should().ContainSingle(w => w.Ticker == "ETH" && w.Status == WalletValueStatus.Unavailable && w.Reason != null);
        result.Should().ContainSingle(w => w.Ticker == "BTC" && w.Status == WalletValueStatus.Available && w.MarketValue == 50000m);
    }

    [Fact]
    public async Task GetWalletValuesAsync_WhenPriceUnknown_ShouldReturnZeroPriceAndMarketValue()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var wallet = new ExternalWallet { UserId = userId, Address = "0xabc", Chain = Chain.Ethereum, Label = "ETH wallet", IsActive = true };
        autoMocker.GetMock<IExternalWalletRepository>().Setup(r => r.GetActiveByUserIdAsync(userId)).ReturnsAsync([wallet]);
        ethClient.Setup(c => c.GetBalanceAsync("0xabc")).ReturnsAsync(2m);
        autoMocker.GetMock<ICryptoPriceClient>().Setup(s => s.GetPriceAsync("ETH")).ReturnsAsync((decimal?)null);

        // Act
        var result = await sut.GetWalletValuesAsync(userId);

        // Assert
        result[0].Price.Should().Be(0m);
        result[0].MarketValue.Should().Be(0m);
        result[0].Status.Should().Be(WalletValueStatus.Available);
    }

    [Fact]
    public async Task GetWalletValuesAsync_WhenNoActiveWallets_ShouldReturnEmptyList()
    {
        // Arrange
        var userId = Guid.NewGuid();
        autoMocker.GetMock<IExternalWalletRepository>().Setup(r => r.GetActiveByUserIdAsync(userId)).ReturnsAsync([]);

        // Act
        var result = await sut.GetWalletValuesAsync(userId);

        // Assert
        result.Should().BeEmpty();
    }
}
