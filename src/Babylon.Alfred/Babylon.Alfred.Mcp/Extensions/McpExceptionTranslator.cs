using ModelContextProtocol;

namespace Babylon.Alfred.Mcp.Extensions;

public static class McpExceptionTranslator
{
    public static Exception Translate(Exception exception)
        => exception is ArgumentException or UnauthorizedAccessException or InvalidOperationException
            ? new McpException(exception.Message)
            : exception;
}
