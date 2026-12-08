namespace Babylon.Alfred.Api.Features.Investments.Shared;

public static class SupportedBrokers
{
    public const string TradeRepublic = "Trade Republic";
    public const string RevolutX = "Revolut X";

    private static readonly HashSet<string> All = [TradeRepublic, RevolutX];

    public static bool IsValid(string broker) => All.Contains(broker);
}
