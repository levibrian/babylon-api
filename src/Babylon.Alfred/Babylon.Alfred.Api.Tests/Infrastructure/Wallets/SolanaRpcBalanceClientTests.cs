using System.Net;
using Babylon.Alfred.Api.Infrastructure.Wallets;
using FluentAssertions;
using Moq;
using Moq.Protected;

namespace Babylon.Alfred.Api.Tests.Infrastructure.Wallets;

public class SolanaRpcBalanceClientTests
{
    private readonly Mock<HttpMessageHandler> httpMessageHandlerMock;
    private readonly HttpClient httpClient;
    private readonly SolanaRpcBalanceClient sut;

    public SolanaRpcBalanceClientTests()
    {
        httpMessageHandlerMock = new Mock<HttpMessageHandler>();
        httpClient = new HttpClient(httpMessageHandlerMock.Object);
        sut = new SolanaRpcBalanceClient(httpClient);
    }

    [Fact]
    public async Task GetBalanceAsync_WithNormalBalance_ShouldReturnLamportsConvertedToSol()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """{"jsonrpc":"2.0","result":{"context":{"slot":1},"value":2500000000},"id":1}""");

        // Act
        var result = await sut.GetBalanceAsync("abc");

        // Assert
        result.Should().Be(2.5m);
    }

    [Fact]
    public async Task GetBalanceAsync_WithEmptyWallet_ShouldReturnZero()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """{"jsonrpc":"2.0","result":{"context":{"slot":1},"value":0},"id":1}""");

        // Act
        var result = await sut.GetBalanceAsync("abc");

        // Assert
        result.Should().Be(0m);
    }

    [Fact]
    public async Task GetBalanceAsync_WithHttpError_ShouldThrow()
    {
        // Arrange
        SetupResponse(HttpStatusCode.InternalServerError, "");

        // Act
        Func<Task> act = async () => await sut.GetBalanceAsync("abc");

        // Assert
        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task GetBalanceAsync_WithRateLimit_ShouldThrow()
    {
        // Arrange
        SetupResponse((HttpStatusCode)429, "");

        // Act
        Func<Task> act = async () => await sut.GetBalanceAsync("abc");

        // Assert
        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task GetBalanceAsync_WithErrorResponse_ShouldThrowInvalidOperationExceptionWithClearMessage()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """{"jsonrpc":"2.0","error":{"code":-32602,"message":"Invalid param: WrongSize"},"id":1}""");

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
