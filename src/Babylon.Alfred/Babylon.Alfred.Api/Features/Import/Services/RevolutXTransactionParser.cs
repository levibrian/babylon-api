using System.Globalization;
using System.IO;
using Babylon.Alfred.Api.Features.Import.Models.Responses;
using Babylon.Alfred.Api.Shared.Data.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Babylon.Alfred.Api.Features.Import.Services;

/// <summary>
/// Parser for the Revolut X connector's transaction detail shape (revx_get_transaction).
/// Only completed buy/sell map to Babylon transactions; send/receive/stake/un_stake/reward
/// are reported as errors (no real case to build against yet), pending/failed are dropped
/// silently, and reverted ids are reported separately so the caller can remove them.
/// </summary>
public static class RevolutXTransactionParser
{
    public const string Source = "RevolutX";

    private static readonly Dictionary<string, string> CurrencyToTicker = new()
    {
        ["BTC"] = "BTC-EUR",
        ["ETH"] = "ETH-EUR",
        ["SOL"] = "SOL-EUR",
        ["LINK"] = "LINK-EUR",
        ["HYPE"] = "HYPE32196-USD"
    };

    public static RevolutXParseResult Parse(string transactionsJson)
    {
        // DateParseHandling.None: keep "processed_date" as a raw string so our own DateTime.Parse
        // controls precision - Newtonsoft's default date auto-detection truncates milliseconds.
        using var reader = new JsonTextReader(new StringReader(transactionsJson)) { DateParseHandling = DateParseHandling.None };
        var array = (JArray)JToken.ReadFrom(reader);
        var rows = new List<ParsedRevolutXRow>();
        var errors = new List<ImportRowError>();
        var reverted = new List<string>();

        foreach (var token in array)
        {
            var id = token.Value<string>("id") ?? string.Empty;
            var status = token.Value<string>("status") ?? string.Empty;
            var type = token.Value<string>("type") ?? string.Empty;

            if (status == "reverted")
            {
                reverted.Add(id);
                continue;
            }

            if (status != "completed")
            {
                continue;
            }

            if (type != "buy" && type != "sell")
            {
                errors.Add(new ImportRowError(id, $"Unsupported Revolut X transaction type: {type}"));
                continue;
            }

            var source = token["source"]!;
            var destination = token["destination"]!;
            var currency = type == "buy" ? destination.Value<string>("currency")! : source.Value<string>("currency")!;

            if (!CurrencyToTicker.TryGetValue(currency, out var ticker))
            {
                errors.Add(new ImportRowError(id, $"No ticker mapping for Revolut X currency {currency}"));
                continue;
            }

            var timestamp = DateTime.Parse(
                token.Value<string>("processed_date")!,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

            rows.Add(type == "buy"
                ? ParseBuy(id, ticker, timestamp, source, destination)
                : ParseSell(id, ticker, timestamp, source, destination));
        }

        return new RevolutXParseResult(rows, errors, reverted);
    }

    private static ParsedRevolutXRow ParseBuy(string id, string ticker, DateTime timestamp, JToken source, JToken destination)
    {
        var sourceAmount = ParseDecimal(source.Value<string>("amount"));
        var shares = ParseDecimal(destination.Value<string>("amount"));
        var feeCrypto = ParseDecimal(destination.Value<string>("fee"));
        var destinationAmountGross = shares + feeCrypto;

        var feesEur = feeCrypto > 0 && destinationAmountGross > 0
            ? sourceAmount * feeCrypto / destinationAmountGross
            : 0m;

        return new ParsedRevolutXRow
        {
            Ticker = ticker,
            TransactionType = TransactionType.Buy,
            Timestamp = timestamp,
            SharesQuantity = shares,
            SharePrice = (sourceAmount - feesEur) / shares,
            Fees = feesEur,
            Fingerprint = id
        };
    }

    private static ParsedRevolutXRow ParseSell(string id, string ticker, DateTime timestamp, JToken source, JToken destination)
    {
        var shares = ParseDecimal(source.Value<string>("amount"));
        var totalAmount = ParseDecimal(destination.Value<string>("amount"));

        return new ParsedRevolutXRow
        {
            Ticker = ticker,
            TransactionType = TransactionType.Sell,
            Timestamp = timestamp,
            SharesQuantity = shares,
            // Fee direction for sells is an open question (no real sell in the history yet, see
            // .ai/planning/revolut-x-import.md) - destination.amount is taken as already net.
            SharePrice = totalAmount / shares,
            Fees = 0m,
            Fingerprint = id
        };
    }

    private static decimal ParseDecimal(string? value)
        => string.IsNullOrWhiteSpace(value) ? 0m : decimal.Parse(value, CultureInfo.InvariantCulture);
}
