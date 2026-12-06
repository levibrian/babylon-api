using System.Text.Json;

namespace Babylon.Alfred.Api.Infrastructure.CryptoPrices;

public class YahooCryptoPriceClient : ICryptoPriceClient
{
    private const string BaseUrl = "https://query2.finance.yahoo.com/v8/finance/chart";
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36";

    private readonly HttpClient httpClient;

    public YahooCryptoPriceClient(HttpClient httpClient)
    {
        this.httpClient = httpClient;
        if (this.httpClient.DefaultRequestHeaders.UserAgent.Count == 0)
        {
            this.httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        }
    }

    public async Task<decimal?> GetPriceAsync(string ticker)
    {
        var requestUri = new Uri($"{BaseUrl}/{Uri.EscapeDataString(ticker)}-EUR?interval=1d&range=1d");

        var response = await httpClient.GetAsync(requestUri);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync();
        return ParsePrice(json);
    }

    private static decimal? ParsePrice(string json)
    {
        using var jsonDoc = JsonDocument.Parse(json);

        if (!jsonDoc.RootElement.TryGetProperty("chart", out var chart))
        {
            return null;
        }

        if (!chart.TryGetProperty("result", out var result) ||
            result.ValueKind != JsonValueKind.Array ||
            result.GetArrayLength() == 0)
        {
            return null;
        }

        var firstResult = result[0];
        if (!firstResult.TryGetProperty("meta", out var meta))
        {
            return null;
        }

        if (meta.TryGetProperty("regularMarketPrice", out var priceElement) &&
            priceElement.ValueKind == JsonValueKind.Number)
        {
            return priceElement.GetDecimal();
        }

        if (meta.TryGetProperty("previousClose", out var prevCloseElement) &&
            prevCloseElement.ValueKind == JsonValueKind.Number)
        {
            return prevCloseElement.GetDecimal();
        }

        return null;
    }
}
