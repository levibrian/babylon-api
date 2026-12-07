using System.ComponentModel;
using System.Security.Claims;
using Babylon.Alfred.Api.Features.Investments.Models.Responses;
using Babylon.Alfred.Api.Features.Investments.Services;
using ModelContextProtocol.Server;

namespace Babylon.Alfred.Mcp.Tools;

[McpServerToolType]
public class SecuritiesTool
{
    [McpServerTool(Name = "add_security")]
    [Description("Adds a security to Babylon by ticker, so it can be targeted or held. Resolves name, type, currency and exchange from the price provider — fails if the ticker isn't found there. Returns the existing security unchanged if it's already known.")]
    public static Task<CompanyDto> AddSecurity(ClaimsPrincipal? user, ISecurityService securityService, string ticker)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            throw new UnauthorizedAccessException("Not authenticated");
        }

        return securityService.CreateOrGetByTickerAsync(ticker);
    }
}
