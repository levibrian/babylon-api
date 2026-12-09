using System.Text.Json;

namespace Babylon.Alfred.Api.Infrastructure.Fx;

/// <summary>
/// ECB reference rates via api.frankfurter.app — free, no API key. Used to convert a security's
/// market price into EUR when it isn't quoted directly in EUR (e.g. HYPE, priced in USD on Yahoo).
/// Returns null on any failure (rate-limited, network, unknown currency) so a transient FX outage
/// degrades a position's market value rather than throwing and breaking the whole portfolio read.
/// </summary>
public class FrankfurterFxClient(HttpClient httpClient) : IFxRateClient
{
    private const string BaseUrl = "https://api.frankfurter.app/latest";

    public async Task<decimal?> GetRateAsync(string from, string to)
    {
        var requestUri = new Uri($"{BaseUrl}?from={Uri.EscapeDataString(from)}&to={Uri.EscapeDataString(to)}");

        try
        {
            var response = await httpClient.GetAsync(requestUri);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var json = await response.Content.ReadAsStringAsync();
            return ParseRate(json, to);
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    private static decimal? ParseRate(string json, string to)
    {
        using var jsonDoc = JsonDocument.Parse(json);

        if (!jsonDoc.RootElement.TryGetProperty("rates", out var rates))
        {
            return null;
        }

        return rates.TryGetProperty(to, out var rateElement) && rateElement.ValueKind == JsonValueKind.Number
            ? rateElement.GetDecimal()
            : null;
    }
}
