using Babylon.Alfred.Api.Features.Import.Models.Responses;
using Babylon.Alfred.Api.Shared.Data.Models;

namespace Babylon.Alfred.Api.Features.Import.Services;

public record ParsedRevolutXRow
{
    public required string Ticker { get; init; }
    public required TransactionType TransactionType { get; init; }
    public required DateTime Timestamp { get; init; }
    public required decimal SharesQuantity { get; init; }
    public required decimal SharePrice { get; init; }
    public required decimal Fees { get; init; }
    public required string Fingerprint { get; init; }
}

public record RevolutXParseResult(
    IReadOnlyList<ParsedRevolutXRow> Rows,
    IReadOnlyList<ImportRowError> Errors,
    IReadOnlyList<string> RevertedFingerprints);
