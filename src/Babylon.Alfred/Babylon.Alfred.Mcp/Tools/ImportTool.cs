using System.ComponentModel;
using System.Security.Claims;
using Babylon.Alfred.Api.Features.Import.Models.Responses;
using Babylon.Alfred.Api.Features.Import.Services;
using Babylon.Alfred.Api.Shared.Extensions;
using ModelContextProtocol.Server;

namespace Babylon.Alfred.Mcp.Tools;

[McpServerToolType]
public class ImportTool
{
    [McpServerTool(Name = "import_trade_republic_csv", ReadOnly = false, Idempotent = true)]
    [Description("Imports a Trade Republic \"Transaction export.csv\" for the signed-in Babylon user. Pass the raw CSV file content as csvContent. Re-importing the same file is safe — already-imported rows are skipped by fingerprint.")]
    public static Task<ImportResult> ImportTradeRepublicCsv(ClaimsPrincipal? user, ICsvImportService csvImportService, string csvContent)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            throw new UnauthorizedAccessException("Not authenticated");
        }

        return csvImportService.ImportTradeRepublicCsv(user.GetUserId(), csvContent);
    }

    [McpServerTool(Name = "import_revolut_x_transactions", ReadOnly = false, Idempotent = true)]
    [Description("Imports Revolut X crypto transactions for the signed-in Babylon user. Pass transactionsJson as a JSON array of revx_get_transaction detail objects (not revx_get_transactions' summary list - that one lacks the fee). Re-importing the same transactions is safe - already-imported ids are skipped. A transaction that comes back reverted deletes the matching previously-imported one.")]
    public static Task<ImportResult> ImportRevolutXTransactions(ClaimsPrincipal? user, IRevolutXImportService revolutXImportService, string transactionsJson)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            throw new UnauthorizedAccessException("Not authenticated");
        }

        return revolutXImportService.ImportRevolutXTransactions(user.GetUserId(), transactionsJson);
    }
}
