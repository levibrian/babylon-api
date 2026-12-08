namespace Babylon.Alfred.Api.Features.Investments.Shared;

public static class SupportedBrokers
{
    public const string TradeRepublic = "Trade Republic";
    public const string RevolutX = "Revolut X";

    public static readonly IReadOnlyList<string> All = [TradeRepublic, RevolutX];

    public static bool IsValid(string broker) => All.Contains(broker);
}
