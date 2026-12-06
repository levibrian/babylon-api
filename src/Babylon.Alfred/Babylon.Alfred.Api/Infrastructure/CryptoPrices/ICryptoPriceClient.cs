namespace Babylon.Alfred.Api.Infrastructure.CryptoPrices;

public interface ICryptoPriceClient
{
    Task<decimal?> GetPriceAsync(string ticker);
}
