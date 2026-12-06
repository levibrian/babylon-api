using System.Text.Json;
using System.Text.Json.Serialization;
using Babylon.Alfred.Api.Shared.Data.Models;

namespace Babylon.Alfred.Api.Infrastructure.Wallets;

public class BlockstreamBalanceClient(HttpClient httpClient) : IChainBalanceClient
{
    private const decimal SatoshisPerBtc = 100_000_000m;

    public Chain Chain => Chain.Bitcoin;

    public async Task<decimal> GetBalanceAsync(string address)
    {
        var requestUri = new Uri($"https://blockstream.info/api/address/{Uri.EscapeDataString(address)}");

        var response = await httpClient.GetAsync(requestUri);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<BlockstreamAddressResponse>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (result?.ChainStats is null)
        {
            throw new InvalidOperationException($"No balance result for address {address}");
        }

        var satoshis = result.ChainStats.FundedTxoSum - result.ChainStats.SpentTxoSum;
        return satoshis / SatoshisPerBtc;
    }

    private class BlockstreamAddressResponse
    {
        [JsonPropertyName("chain_stats")]
        public ChainStats? ChainStats { get; set; }
    }

    private class ChainStats
    {
        [JsonPropertyName("funded_txo_sum")]
        public long FundedTxoSum { get; set; }

        [JsonPropertyName("spent_txo_sum")]
        public long SpentTxoSum { get; set; }
    }
}
