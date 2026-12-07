namespace Game.Engine;

public static class AiStrategyIds
{
    public const string Random = "random";
    public const string Aggressive = "aggressive";
    public const string Defensive = "defensive";
    public const string Expansionist = "expansionist";
    public const string Balanced = "balanced";

    public static IReadOnlyList<string> All { get; } =
    [
        Random,
        Aggressive,
        Defensive,
        Expansionist,
        Balanced
    ];

    public static bool IsValid(string strategyId) =>
        All.Contains(strategyId, StringComparer.OrdinalIgnoreCase);
}
