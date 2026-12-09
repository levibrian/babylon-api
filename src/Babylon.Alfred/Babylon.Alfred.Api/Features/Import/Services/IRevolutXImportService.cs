using Babylon.Alfred.Api.Features.Import.Models.Responses;

namespace Babylon.Alfred.Api.Features.Import.Services;

public interface IRevolutXImportService
{
    Task<ImportResult> ImportRevolutXTransactions(Guid userId, string transactionsJson);
}
