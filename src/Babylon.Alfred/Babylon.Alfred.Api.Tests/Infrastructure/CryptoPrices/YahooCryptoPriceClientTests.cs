using System.Net;
using Babylon.Alfred.Api.Infrastructure.CryptoPrices;
using FluentAssertions;
using Moq;
using Moq.Protected;

namespace Babylon.Alfred.Api.Tests.Infrastructure.CryptoPrices;

public class YahooCryptoPriceClientTests
{
    private readonly Mock<HttpMessageHandler> httpMessageHandlerMock;
    private readonly HttpClient httpClient;
    private readonly YahooCryptoPriceClient sut;

    public YahooCryptoPriceClientTests()
    {
        httpMessageHandlerMock = new Mock<HttpMessageHandler>();
        httpClient = new HttpClient(httpMessageHandlerMock.Object);
        sut = new YahooCryptoPriceClient(httpClient);
    }

    [Fact]
    public async Task GetPriceAsync_WithRegularMarketPrice_ShouldReturnPrice()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """
        {"chart":{"result":[{"meta":{"currency":"EUR","regularMarketPrice":55000.5}}],"error":null}}
        """);

        // Act
        var result = await sut.GetPriceAsync("BTC");

        // Assert
        result.Should().Be(55000.5m);
    }

    [Fact]
    public async Task GetPriceAsync_WithOnlyPreviousClose_ShouldReturnPreviousClose()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """
        {"chart":{"result":[{"meta":{"currency":"EUR","previousClose":3000.25}}],"error":null}}
        """);

        // Act
        var result = await sut.GetPriceAsync("ETH");

        // Assert
        result.Should().Be(3000.25m);
    }

    [Fact]
    public async Task GetPriceAsync_WithTickerNotFound_ShouldReturnNull()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """
        {"chart":{"result":null,"error":{"code":"Not Found","description":"No data found"}}}
        """);

        // Act
        var result = await sut.GetPriceAsync("NOTATICKER");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetPriceAsync_WithHttpError_ShouldThrow()
    {
        // Arrange
        SetupResponse(HttpStatusCode.InternalServerError, "");

        // Act
        Func<Task> act = async () => await sut.GetPriceAsync("BTC");

        // Assert
        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [Fact]
    public async Task GetPriceAsync_WithRateLimit_ShouldThrow()
    {
        // Arrange
        SetupResponse((HttpStatusCode)429, "");

        // Act
        Func<Task> act = async () => await sut.GetPriceAsync("BTC");

        // Assert
        await act.Should().ThrowAsync<HttpRequestException>();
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
