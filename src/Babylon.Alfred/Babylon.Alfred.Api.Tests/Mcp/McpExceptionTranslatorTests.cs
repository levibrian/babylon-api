using Babylon.Alfred.Mcp.Extensions;
using FluentAssertions;
using ModelContextProtocol;

namespace Babylon.Alfred.Api.Tests.Mcp;

public class McpExceptionTranslatorTests
{
    [Theory]
    [InlineData(typeof(ArgumentException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(InvalidOperationException))]
    public void Translate_WithKnownValidationException_ReturnsMcpExceptionWithSameMessage(Type exceptionType)
    {
        var original = (Exception)Activator.CreateInstance(exceptionType, "Unknown ticker(s): HYPE-EUR")!;

        var translated = McpExceptionTranslator.Translate(original);

        translated.Should().BeOfType<McpException>();
        translated.Message.Should().Be("Unknown ticker(s): HYPE-EUR");
    }

    [Fact]
    public void Translate_WithUnexpectedException_ReturnsSameException()
    {
        var original = new InvalidCastException("boom");

        var translated = McpExceptionTranslator.Translate(original);

        translated.Should().BeSameAs(original);
    }

    [Fact]
    public void Translate_WithAlreadyMcpException_ReturnsSameExceptionNotDoubleWrapped()
    {
        var original = new McpException("Unknown ticker(s): HYPE-EUR");

        var translated = McpExceptionTranslator.Translate(original);

        translated.Should().BeSameAs(original);
    }
}
