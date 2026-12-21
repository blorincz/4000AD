namespace Game.Engine;

public sealed class GameState
{
    public string ScenarioId { get; init; } = string.Empty;
    public string ScenarioName { get; init; } = string.Empty;
    public string VariantId { get; init; } = string.Empty;
    public string VariantName { get; init; } = string.Empty;
    public int PlayerCount { get; init; }
    public bool AllowUndeclaredWarpDestinations { get; init; }
    public bool UseDiceBattleResolution { get; init; }
    public bool RerollTiedBattleDice { get; init; }
    public bool UseBattleDiceModifiers { get; init; }
    public int TurnNumber { get; set; }
    public string PhaseId { get; set; } = "setup";
    public int? CurrentSeatNumber { get; set; }
    public int CurrentForceIndex { get; set; } = -1;
    public string CurrentForceId { get; set; } = string.Empty;
    public int NextWarpJourneyNumber { get; set; } = 1;
    public int NextBattleNumber { get; set; } = 1;
    public string PendingEliminationForceId { get; set; } = string.Empty;
    public string WinnerId { get; set; } = string.Empty;
    public string WinnerName { get; set; } = string.Empty;
    public string ResultMessage { get; set; } = string.Empty;
    public List<GameSeatState> Seats { get; init; } = [];
    public List<GameForceState> Forces { get; init; } = [];
    public List<GameStarState> Stars { get; init; } = [];
    public List<WarpJourneyState> WarpJourneys { get; init; } = [];
    public List<GameBattleState> PendingBattles { get; init; } = [];
    public List<GameRulePolicyState> RulePolicies { get; init; } = [];
    public List<GameEventState> Events { get; init; } = [];
}

public sealed class GameSeatState
{
    public int SeatNumber { get; init; }
    public string PlayerId { get; init; } = string.Empty;
    public string PlayerName { get; init; } = string.Empty;
    public bool IsAi { get; set; }
    public string StrategyId { get; set; } = string.Empty;
    public List<string> ForceIds { get; init; } = [];
    public List<string> TeamIds { get; init; } = [];
}

public sealed class GameForceState
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Color { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public int? SeatNumber { get; init; }
    public string TeamId { get; init; } = string.Empty;
    public string HomeStarId { get; init; } = string.Empty;
    public int StartingShips { get; init; }
    public bool HasDepartedThisTurn { get; set; }
    public bool HasWonBattleThisTurn { get; set; }
    public bool IsEliminated { get; set; }
    public int? EliminationDueTurnNumber { get; set; }
    public string CapturedHomeStarByForceId { get; set; } = string.Empty;
    public int ResourceBalance { get; set; }
}

public sealed class GameStarState
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public bool HasPopulation { get; init; }
    public bool HasResources { get; init; }
    public bool IsHomeStar { get; init; }
    public string HomeForceId { get; init; } = string.Empty;
    public string ControllerForceId { get; set; } = string.Empty;
    public List<ShipStackState> ShipStacks { get; init; } = [];
}

public sealed class ShipStackState
{
    public string ForceId { get; init; } = string.Empty;
    public int ShipCount { get; set; }
}

public sealed class WarpJourneyState
{
    public string Id { get; init; } = string.Empty;
    public string OwnerForceId { get; init; } = string.Empty;
    public int WarpNumber { get; init; }
    public string OriginStarId { get; init; } = string.Empty;
    public string DestinationStarId { get; set; } = string.Empty;
    public int TravelTimeTurns { get; set; }
    public int HyperspaceLevel { get; set; }
    public int LastAdvancedTurnNumber { get; set; }
    public int LastDecisionTurnNumber { get; set; }
    public bool IsDestinationUncommitted { get; set; }
    public bool IsArrivalPendingResolution { get; set; }
    public bool IsArrivalBlockedByCombat { get; set; }
    public string ActiveBattleId { get; set; } = string.Empty;
    public List<ShipStackState> ShipStacks { get; init; } = [];
}

public sealed class GameBattleState
{
    public string Id { get; init; } = string.Empty;
    public string AttackingForceId { get; init; } = string.Empty;
    public string DestinationStarId { get; init; } = string.Empty;
    public string RetreatDestinationStarId { get; set; } = string.Empty;
    public List<string> AttackingJourneyIds { get; init; } = [];
    public int RoundNumber { get; set; }
    public bool HasStarted { get; set; }
    public bool IsAwaitingAttackerDecision { get; set; }
    public List<string> RoundSummaries { get; init; } = [];
}

public sealed class GameRulePolicyState
{
    public string Category { get; init; } = string.Empty;
    public string Id { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
}

public sealed class GameEventState
{
    public int Sequence { get; init; }
    public int TurnNumber { get; init; }
    public int? SeatNumber { get; init; }
    public string ForceId { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}
