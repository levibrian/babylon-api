using System.Net;
using Babylon.Alfred.Api.Infrastructure.Fx;
using FluentAssertions;
using Moq;
using Moq.Protected;

namespace Babylon.Alfred.Api.Tests.Infrastructure.Fx;

public class FrankfurterFxClientTests
{
    private readonly Mock<HttpMessageHandler> httpMessageHandlerMock;
    private readonly HttpClient httpClient;
    private readonly FrankfurterFxClient sut;

    public FrankfurterFxClientTests()
    {
        httpMessageHandlerMock = new Mock<HttpMessageHandler>();
        httpClient = new HttpClient(httpMessageHandlerMock.Object);
        sut = new FrankfurterFxClient(httpClient);
    }

    [Fact]
    public async Task GetRateAsync_WithValidPair_ShouldReturnRate()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """
        {"amount":1.0,"base":"USD","date":"2026-12-07","rates":{"EUR":0.92}}
        """);

        // Act
        var result = await sut.GetRateAsync("USD", "EUR");

        // Assert
        result.Should().Be(0.92m);
    }

    [Fact]
    public async Task GetRateAsync_WithMissingTargetCurrency_ShouldReturnNull()
    {
        // Arrange
        SetupResponse(HttpStatusCode.OK, """
        {"amount":1.0,"base":"USD","date":"2026-12-07","rates":{}}
        """);

        // Act
        var result = await sut.GetRateAsync("USD", "EUR");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task GetRateAsync_WithHttpError_ShouldReturnNull()
    {
        // Arrange
        SetupResponse(HttpStatusCode.InternalServerError, "");

        // Act
        var result = await sut.GetRateAsync("USD", "EUR");

        // Assert
        result.Should().BeNull();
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
