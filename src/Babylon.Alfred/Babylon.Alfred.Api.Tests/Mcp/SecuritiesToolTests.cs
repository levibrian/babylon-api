using System.Security.Claims;
using Babylon.Alfred.Api.Features.Investments.Models.Responses;
using Babylon.Alfred.Api.Features.Investments.Services;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Mcp.Tools;
using FluentAssertions;
using Moq;

namespace Babylon.Alfred.Api.Tests.Mcp;

public class SecuritiesToolTests
{
    [Fact]
    public async Task AddSecurity_ReturnsServiceResultForTicker()
    {
        var user = Principal();
        var expected = new CompanyDto("HYPE-EUR", "Hyperliquid", SecurityType.Crypto);
        var securityService = new Mock<ISecurityService>();
        securityService.Setup(x => x.CreateOrGetByTickerAsync("HYPE-EUR")).ReturnsAsync(expected);

        var result = await SecuritiesTool.AddSecurity(user, securityService.Object, "HYPE-EUR");

        result.Should().BeSameAs(expected);
        securityService.Verify(x => x.CreateOrGetByTickerAsync("HYPE-EUR"), Times.Once);
    }

    [Fact]
    public async Task AddSecurity_WithoutAuthenticatedUser_Throws()
    {
        var securityService = new Mock<ISecurityService>();

        Func<Task> act = () => SecuritiesTool.AddSecurity(
            new ClaimsPrincipal(new ClaimsIdentity()), securityService.Object, "HYPE-EUR");

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    private static ClaimsPrincipal Principal()
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "test"));
}
