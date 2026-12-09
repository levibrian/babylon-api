using Babylon.Alfred.Api.Features.Import.Models.Responses;
using Babylon.Alfred.Api.Features.Investments.Models.Requests;
using Babylon.Alfred.Api.Features.Investments.Services;
using Babylon.Alfred.Api.Features.Investments.Shared;
using Babylon.Alfred.Api.Shared.Data.Models;
using Babylon.Alfred.Api.Shared.Repositories;

namespace Babylon.Alfred.Api.Features.Import.Services;

public class RevolutXImportService(
    ITransactionRepository transactionRepository,
    ISecurityRepository securityRepository,
    ITransactionService transactionService)
    : IRevolutXImportService
{
    public async Task<ImportResult> ImportRevolutXTransactions(Guid userId, string transactionsJson)
    {
        var parsed = RevolutXTransactionParser.Parse(transactionsJson);

        var reverted = 0;
        foreach (var fingerprint in parsed.RevertedFingerprints)
        {
            var existing = await transactionRepository.GetByImportFingerprintAsync(userId, fingerprint);
            if (existing != null)
            {
                await transactionService.Delete(userId, existing.Id);
                reverted++;
            }
        }

        var existingFingerprints = await transactionRepository.GetExistingImportFingerprintsAsync(
            userId, parsed.Rows.Select(r => r.Fingerprint));

        var newRows = parsed.Rows.Where(r => !existingFingerprints.Contains(r.Fingerprint)).ToList();
        var skippedDuplicates = parsed.Rows.Count - newRows.Count;

        var tickers = newRows.Select(r => r.Ticker).Distinct().ToList();
        var securitiesByTicker = new Dictionary<string, Security>();
        foreach (var ticker in tickers)
        {
            var security = await securityRepository.GetByTickerAsync(ticker);
            if (security != null)
            {
                securitiesByTicker[ticker] = security;
            }
        }

        var errors = new List<ImportRowError>(parsed.Errors);
        var requests = new List<CreateTransactionRequest>();

        foreach (var row in newRows)
        {
            if (!securitiesByTicker.ContainsKey(row.Ticker))
            {
                errors.Add(new ImportRowError(row.Fingerprint, $"No security found for ticker {row.Ticker}"));
                continue;
            }

            requests.Add(new CreateTransactionRequest
            {
                Ticker = row.Ticker,
                TransactionType = row.TransactionType,
                Timestamp = row.Timestamp,
                SharesQuantity = row.SharesQuantity,
                SharePrice = row.SharePrice,
                Fees = row.Fees,
                ImportSource = RevolutXTransactionParser.Source,
                ImportFingerprint = row.Fingerprint,
                Broker = SupportedBrokers.RevolutX
            });
        }

        if (requests.Count > 0)
        {
            await transactionService.CreateBulk(userId, requests);
        }

        return new ImportResult
        {
            Imported = requests.Count,
            SkippedDuplicates = skippedDuplicates,
            Reverted = reverted,
            Errors = errors
        };
    }
}
