using System.Collections.Generic;

namespace Game.Scenarios;

public sealed class PlayersDefinition
{
    public List<PlayerDefinition> Players { get; init; } = [];
    public List<ForceDefinition> Forces { get; init; } =
    [
        new() { Id = "force-light-red", Name = "Light Red", Color = "#E57373" },
        new() { Id = "force-red", Name = "Red", Color = "#C62828" },
        new() { Id = "force-light-green", Name = "Light Green", Color = "#81C784" },
        new() { Id = "force-green", Name = "Green", Color = "#2E7D32" }
    ];
    public List<StartingAssetDefinition> StartingAssets { get; init; } = [];
}

public sealed class ForceDefinition
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Color { get; init; } = string.Empty;
}

public sealed class PlayerDefinition
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Color { get; init; } = string.Empty;
    public bool IsAi { get; init; }
}

public sealed class StartingAssetDefinition
{
    public string PlayerId { get; init; } = string.Empty;
    public string StarId { get; init; } = string.Empty;
    public int ShipCount { get; init; }
}
