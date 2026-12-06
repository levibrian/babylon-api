using System.Globalization;
using System.Text;
using System.Text.Json;
using Babylon.Alfred.Api.Shared.Data.Models;

namespace Babylon.Alfred.Api.Infrastructure.Wallets;

public class EthereumRpcBalanceClient(HttpClient httpClient) : IChainBalanceClient
{
    private const decimal WeiPerEth = 1_000_000_000_000_000_000m;
    private const string RpcUri = "https://ethereum-rpc.publicnode.com";

    public Chain Chain => Chain.Ethereum;

    public async Task<decimal> GetBalanceAsync(string address)
    {
        var requestBody = new
        {
            jsonrpc = "2.0",
            id = 1,
            method = "eth_getBalance",
            @params = new[] { address, "latest" }
        };

        var content = new StringContent(JsonSerializer.Serialize(requestBody), Encoding.UTF8, "application/json");
        var response = await httpClient.PostAsync(RpcUri, content);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync();
        var result = JsonSerializer.Deserialize<EthereumRpcResponse>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        if (result?.Result is null)
        {
            throw new InvalidOperationException($"No balance result for address {address}");
        }

        var hex = result.Result.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? result.Result[2..] : result.Result;
        if (hex.Length == 0)
        {
            hex = "0";
        }

        var wei = System.Numerics.BigInteger.Parse("0" + hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return (decimal)wei / WeiPerEth;
    }

    private class EthereumRpcResponse
    {
        public string? Result { get; set; }
    }
}
