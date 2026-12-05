using System.Collections.Generic;

namespace Game.Scenarios;

public sealed class VariantCatalogDefinition
{
    public List<GameVariantDefinition> Variants { get; init; } = [];
}

public sealed class GameVariantDefinition
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public List<int> AllowedPlayerCounts { get; init; } = [];
    public List<VariantForceSetupDefinition> ForceSetups { get; init; } = [];
    public List<SeatForceAssignmentDefinition> SeatForceAssignments { get; init; } = [];
}

public sealed class VariantForceSetupDefinition
{
    public string ForceId { get; init; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public string HomeStarId { get; set; } = string.Empty;
    public int StartingShips { get; set; } = 15;
}

public sealed class SeatForceAssignmentDefinition
{
    public int PlayerCount { get; init; }
    public int SeatNumber { get; init; }
    public string ForceId { get; init; } = string.Empty;
    public string TeamId { get; set; } = string.Empty;
}
