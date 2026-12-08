namespace Babylon.Alfred.Api.Infrastructure.Fx;

public interface IFxRateClient
{
    Task<decimal?> GetRateAsync(string from, string to);
}
