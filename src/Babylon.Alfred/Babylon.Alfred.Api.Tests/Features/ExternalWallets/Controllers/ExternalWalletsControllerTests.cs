using AutoFixture;
using Babylon.Alfred.Api.Features.ExternalWallets.Controllers;
using Babylon.Alfred.Api.Features.ExternalWallets.Models.Requests;
using Babylon.Alfred.Api.Features.ExternalWallets.Models.Responses;
using Babylon.Alfred.Api.Features.ExternalWallets.Services;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Api.Shared.Models;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Moq.AutoMock;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Babylon.Alfred.Api.Tests.Features.ExternalWallets.Controllers;

public class ExternalWalletsControllerTests
{
    private readonly Fixture fixture = new();
    private readonly AutoMocker autoMocker = new();
    private readonly ExternalWalletsController sut;
    private readonly Guid userId = Guid.NewGuid();

    public ExternalWalletsControllerTests()
    {
        sut = autoMocker.CreateInstance<ExternalWalletsController>();
        var identity = new ClaimsIdentity(new[] { new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()) }, "TestAuthType");
        sut.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
    }

    [Fact]
    public async Task AddWallet_ShouldAddWalletForAuthenticatedUserAndReturnCreated()
    {
        // Arrange
        var request = new AddWalletRequest { Address = "0xabc", Chain = Chain.Ethereum, Label = "MetaMask — ETH" };

        // Act
        var result = await sut.AddWallet(request);

        // Assert
        result.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(201);
        autoMocker.GetMock<IExternalWalletService>()
            .Verify(x => x.AddWalletAsync(userId, request.Address, request.Chain, request.Label), Times.Once);
    }

    [Fact]
    public async Task GetValue_ShouldReturnOkWithAuthenticatedUsersWalletValues()
    {
        // Arrange
        var values = fixture.CreateMany<WalletValueDto>().ToList();
        autoMocker.GetMock<IExternalWalletService>()
            .Setup(x => x.GetWalletValuesAsync(userId))
            .ReturnsAsync(values);

        // Act
        var result = await sut.GetValue();

        // Assert
        var okResult = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var apiResponse = okResult.Value.Should().BeOfType<ApiResponse<List<WalletValueDto>>>().Subject;
        apiResponse.Data.Should().BeEquivalentTo(values);
    }
}
