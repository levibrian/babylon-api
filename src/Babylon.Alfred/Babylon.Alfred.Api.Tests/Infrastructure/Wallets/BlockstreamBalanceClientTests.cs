using System.Net;
using Babylon.Alfred.Api.Infrastructure.Wallets;
using FluentAssertions;
using Moq;
using Moq.Protected;

namespace Babylon.Alfred.Api.Tests.Infrastructure.Wallets;

public class BlockstreamBalanceClientTests
{
    private readonly Mock<HttpMessageHandler> httpMessageHandlerMock;
    private readonly HttpClient httpClient;
    private readonly BlockstreamBalanceClient sut;

    public BlockstreamBalanceClientTests()
    {
        httpMessageHandlerMock = new Mock<HttpMessageHandler>();
        httpClient = new HttpClient(httpMessageHandlerMock.Object);
        sut = new BlockstreamBalanceClient(httpClient);
    }

    [Fact]
    public async Task GetBalanceAsync_WithNormalBalance_ShouldReturnSatoshisConvertedToBtc()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """{"chain_stats":{"funded_txo_sum":150000000,"spent_txo_sum":50000000},"mempool_stats":{"funded_txo_sum":0,"spent_txo_sum":0}}""");

        // Act
        var result = await sut.GetBalanceAsync("bc1qabc");

        // Assert
        result.Should().Be(1m);
    }

    [Fact]
    public async Task GetBalanceAsync_WithEmptyWallet_ShouldReturnZero()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """{"chain_stats":{"funded_txo_sum":0,"spent_txo_sum":0},"mempool_stats":{"funded_txo_sum":0,"spent_txo_sum":0}}""");

        // Act
        var result = await sut.GetBalanceAsync("bc1qabc");

        // Assert
        result.Should().Be(0m);
    }

    [Fact]
    public async Task GetBalanceAsync_WithHttpError_ShouldThrow()
    {
        // Arrange
        SetupResponse(HttpStatusCode.InternalServerError, "");

        // Act
        Func<Task> act = async () => await sut.GetBalanceAsync("bc1qabc");

        // Assert
        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task GetBalanceAsync_WithRateLimit_ShouldThrow()
    {
        // Arrange
        SetupResponse((HttpStatusCode)429, "");

        // Act
        Func<Task> act = async () => await sut.GetBalanceAsync("bc1qabc");

        // Assert
        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task GetBalanceAsync_WithMalformedResponse_ShouldThrowInvalidOperationExceptionWithClearMessage()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """{}""");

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
