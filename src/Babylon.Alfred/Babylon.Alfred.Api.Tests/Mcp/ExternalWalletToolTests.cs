using System.Security.Claims;
using Babylon.Alfred.Api.Features.ExternalWallets.Models.Responses;
using Babylon.Alfred.Api.Features.ExternalWallets.Services;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Mcp.Tools;
using FluentAssertions;
using Moq;

namespace Babylon.Alfred.Api.Tests.Mcp;

public class ExternalWalletToolTests
{
    [Fact]
    public async Task AddWallet_CallsServiceWithCallerUserId()
    {
        var userId = Guid.NewGuid();
        var user = Principal(userId);
        var walletService = new Mock<IExternalWalletService>();

        await ExternalWalletTool.AddWallet(user, walletService.Object, "0xabc", Chain.Ethereum, "MetaMask — ETH");

        walletService.Verify(x => x.AddWalletAsync(userId, "0xabc", Chain.Ethereum, "MetaMask — ETH"), Times.Once);
    }

    [Fact]
    public async Task AddWallet_WithoutAuthenticatedUser_Throws()
    {
        var walletService = new Mock<IExternalWalletService>();

        Func<Task> act = () => ExternalWalletTool.AddWallet(new ClaimsPrincipal(new ClaimsIdentity()), walletService.Object, "0xabc", Chain.Ethereum, "label");

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task GetWalletValue_CallsServiceWithCallerUserId()
    {
        var userId = Guid.NewGuid();
        var user = Principal(userId);
        var walletService = new Mock<IExternalWalletService>();
        var values = new List<WalletValueDto> { new() { Ticker = "ETH" } };
        walletService.Setup(x => x.GetWalletValuesAsync(userId)).ReturnsAsync(values);

        var result = await ExternalWalletTool.GetWalletValue(user, walletService.Object);

        result.Should().BeEquivalentTo(values);
    }

    [Fact]
    public async Task GetWalletValue_WithoutAuthenticatedUser_Throws()
    {
        var walletService = new Mock<IExternalWalletService>();

        Func<Task> act = () => ExternalWalletTool.GetWalletValue(new ClaimsPrincipal(new ClaimsIdentity()), walletService.Object);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    private static ClaimsPrincipal Principal(Guid userId)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test"));
}
