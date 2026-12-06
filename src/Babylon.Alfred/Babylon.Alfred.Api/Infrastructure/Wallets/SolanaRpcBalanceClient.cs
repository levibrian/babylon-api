using System.Text;
using System.Text.Json;
using Babylon.Alfred.Api.Shared.Data.Models;

namespace Babylon.Alfred.Api.Infrastructure.Wallets;

public class SolanaRpcBalanceClient(HttpClient httpClient) : IChainBalanceClient
{
    private const decimal LamportsPerSol = 1_000_000_000m;
    private const string RpcUri = "https://api.mainnet-beta.solana.com";

    public Chain Chain => Chain.Solana;

    public async Task<decimal> GetBalanceAsync(string address)
    {
        var requestBody = new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "getBalance",
            @params = new[] { address }
        };

        var content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");
        var response = await httpClient.PostAsync(RpcUri, content);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<SolanaRpcResponse>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (result?.Result is null)
        {
            throw new InvalidOperationException($"No balance result for address {address}");
        }

        var lamports = result.Result.Value;
        return lamports / LamportsPerSol;
    }

    private class SolanaRpcResponse
    {
        public SolanaRpcResult? Result { get; set; }
    }

    private class SolanaRpcResult
    {
        public long Value { get; set; }
    }
}
