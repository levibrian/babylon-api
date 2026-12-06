using System.Net;
using Babylon.Alfred.Api.Infrastructure.Wallets;
using FluentAssertions;
using Moq;
using Moq.Protected;

namespace Babylon.Alfred.Api.Tests.Infrastructure.Wallets;

public class EthereumRpcBalanceClientTests
{
    private readonly Mock<HttpMessageHandler> httpMessageHandlerMock;
    private readonly HttpClient httpClient;
    private readonly EthereumRpcBalanceClient sut;

    public EthereumRpcBalanceClientTests()
    {
        httpMessageHandlerMock = new Mock<HttpMessageHandler>();
        httpClient = new HttpClient(httpMessageHandlerMock.Object);
        sut = new EthereumRpcBalanceClient(httpClient);
    }

    [Fact]
    public async Task GetBalanceAsync_WithNormalBalance_ShouldReturnWeiConvertedToEth()
    {
        // Arrange
        // 1.5 ETH = 1500000000000000000 wei = 0x14D1120D7B160000
        SetupResponse(HttpStatusCode.OK, """{"jsonrpc":"2.0","id":1,"result":"0x14d1120d7b160000"}""");

        // Act
        var result = await sut.GetBalanceAsync("0xabc");

        // Assert
        result.Should().Be(1.5m);
    }

    [Fact]
    public async Task GetBalanceAsync_WithEmptyWallet_ShouldReturnZero()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """{"jsonrpc":"2.0","id":1,"result":"0x0"}""");

        // Act
        var result = await sut.GetBalanceAsync("0xabc");

        // Assert
        result.Should().Be(0m);
    }

    [Fact]
    public async Task GetBalanceAsync_WithHttpError_ShouldThrow()
    {
        // Arrange
        SetupResponse(HttpStatusCode.InternalServerError, "");

        // Act
        Func<Task> act = async () => await sut.GetBalanceAsync("0xabc");

        // Assert
        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task GetBalanceAsync_WithRateLimit_ShouldThrow()
    {
        // Arrange
        SetupResponse((HttpStatusCode)429, "");

        // Act
        Func<Task> act = async () => await sut.GetBalanceAsync("0xabc");

        // Assert
        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task GetBalanceAsync_WithErrorResponse_ShouldThrowInvalidOperationExceptionWithClearMessage()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """{"jsonrpc":"2.0","id":1,"error":{"code":-32602,"message":"invalid argument 0: json: cannot unmarshal"}}""");

        // Act
        Func<Task> act = async () => await sut.GetBalanceAsync("not-a-real-address");

        // Assert
        var exception = await act.Should().ThrowAsync<InvalidOperationException>();
        exception.Which.Message.Should().Contain("not-a-real-address");
    }

    private void SetupResponse(HttpStatusCode statusCode, string content)
    {
        httpMessageHandlerMock
            .Protected()
            .Setup<Task<HttpResponseMessage>>(
                "SendAsync",
                ItExpr.IsAny<HttpRequestMessage>(),
                ItExpr.IsAny<CancellationToken>()
            )
            .ReturnsAsync(new HttpResponseMessage
            {
                StatusCode = statusCode,
                Content = new StringContent(content)
            });
    }
}
