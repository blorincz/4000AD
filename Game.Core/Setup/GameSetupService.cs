using System.Linq;
using Game.Scenarios;

namespace Game.Engine;

public sealed class GameSetupService
{
    public GameState CreateNewGame(
        ScenarioData scenarioData,
        string variantId,
        int playerCount,
        bool allowUndeclaredWarpDestinations = true,
        bool useDiceBattleResolution = false,
        bool rerollTiedBattleDice = false,
        bool useBattleDiceModifiers = false)
    {
        var errors = new List<string>();
        var variant = scenarioData.Variants.Variants.Find(candidate => candidate.Id == variantId);
        if (variant == null)
        {
            throw new GameSetupException([$"Unknown variant '{variantId}'."]);
        }

        if (!variant.AllowedPlayerCounts.Contains(playerCount))
        {
            errors.Add($"Variant '{variant.Name}' does not allow {playerCount} players.");
        }

        var forceDefinitions = scenarioData.Players.Forces.ToDictionary(force => force.Id);
        var starDefinitions = scenarioData.Galaxy.Stars.ToDictionary(star => star.Id);
        var forceSetups = variant.ForceSetups
            .GroupBy(setup => setup.ForceId)
            .ToDictionary(group => group.Key, group => group.First());
        var activeSetups = variant.ForceSetups.Where(setup => setup.IsActive).ToList();
        if (activeSetups.Count == 0)
        {
            errors.Add($"Variant '{variant.Name}' has no active forces.");
        }

        var homeStarIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var setup in activeSetups)
        {
            if (!forceDefinitions.ContainsKey(setup.ForceId))
            {
                errors.Add($"Variant '{variant.Name}' references unknown force '{setup.ForceId}'.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(setup.HomeStarId))
            {
                errors.Add($"Active force '{setup.ForceId}' has no Home Star assigned.");
            }
            else if (!starDefinitions.TryGetValue(setup.HomeStarId, out var homeStar))
            {
                errors.Add($"Force '{setup.ForceId}' references unknown Home Star '{setup.HomeStarId}'.");
            }
            else if (!homeStar.IsHomeStar)
            {
                errors.Add($"Star '{homeStar.Name}' is not marked as a Home Star candidate.");
            }
            else if (!homeStarIds.Add(setup.HomeStarId))
            {
                errors.Add($"Home Star '{setup.HomeStarId}' is assigned to multiple forces.");
            }

            if (setup.StartingShips < 0)
            {
                errors.Add($"Force '{setup.ForceId}' has a negative starting ship count.");
            }
        }

        var assignments = variant.SeatForceAssignments
            .Where(assignment => assignment.PlayerCount == playerCount)
            .ToList();
        var assignmentsByForce = new Dictionary<string, SeatForceAssignmentDefinition>(StringComparer.Ordinal);
        foreach (var assignment in assignments)
        {
            if (assignment.SeatNumber < 1 || assignment.SeatNumber > playerCount)
            {
                errors.Add($"Seat assignment has invalid seat number {assignment.SeatNumber}.");
            }

            if (!forceSetups.TryGetValue(assignment.ForceId, out var forceSetup) || !forceSetup.IsActive)
            {
                errors.Add($"Seat {assignment.SeatNumber} is assigned inactive or unknown force '{assignment.ForceId}'.");
                continue;
            }

            if (!assignmentsByForce.TryAdd(assignment.ForceId, assignment))
            {
                errors.Add($"Force '{assignment.ForceId}' is assigned to more than one seat.");
            }
        }

        foreach (var setup in activeSetups)
        {
            if (!assignmentsByForce.ContainsKey(setup.ForceId))
            {
                errors.Add($"Active force '{setup.ForceId}' has no seat assignment for {playerCount} players.");
            }
        }

        for (var seatNumber = 1; seatNumber <= playerCount; seatNumber++)
        {
            if (!assignments.Any(assignment => assignment.SeatNumber == seatNumber))
            {
                errors.Add($"Seat {seatNumber} has no active force assigned for {playerCount} players.");
            }
        }

        var playerDefinitionsById = scenarioData.Players.Players.ToDictionary(player => player.Id);
        var startingAssets = new List<(StartingAssetDefinition Asset, string ForceId)>();
        foreach (var asset in scenarioData.Players.StartingAssets)
        {
            if (!playerDefinitionsById.TryGetValue(asset.PlayerId, out var player))
            {
                errors.Add($"Starting asset references unknown player '{asset.PlayerId}'.");
                continue;
            }

            var playerIndex = scenarioData.Players.Players.IndexOf(player);
            var seatNumber = playerIndex + 1;
            if (seatNumber > playerCount)
            {
                errors.Add($"Starting asset player '{asset.PlayerId}' is not part of this {playerCount}-player setup.");
                continue;
            }

            var seatAssignments = assignments.Where(assignment => assignment.SeatNumber == seatNumber).ToList();
            if (seatAssignments.Count != 1)
            {
                errors.Add(
                    $"Starting assets for player '{asset.PlayerId}' cannot be assigned because seat {seatNumber} controls {seatAssignments.Count} forces.");
                continue;
            }

            if (!starDefinitions.ContainsKey(asset.StarId))
            {
                errors.Add($"Starting asset references unknown star '{asset.StarId}'.");
                continue;
            }

            if (asset.ShipCount < 0)
            {
                errors.Add($"Starting asset for player '{asset.PlayerId}' has a negative ship count.");
                continue;
            }

            startingAssets.Add((asset, seatAssignments[0].ForceId));
        }

        if (errors.Count > 0)
        {
            throw new GameSetupException(errors);
        }

        var assignmentsBySeat = assignments
            .GroupBy(assignment => assignment.SeatNumber)
            .ToDictionary(group => group.Key, group => group.ToList());
        var state = new GameState
        {
            ScenarioId = scenarioData.Scenario.Id,
            ScenarioName = scenarioData.Scenario.Name,
            VariantId = variant.Id,
            VariantName = variant.Name,
            PlayerCount = playerCount,
            AllowUndeclaredWarpDestinations = allowUndeclaredWarpDestinations,
            UseDiceBattleResolution = useDiceBattleResolution,
            RerollTiedBattleDice = rerollTiedBattleDice,
            UseBattleDiceModifiers = useBattleDiceModifiers,
            TurnNumber = 0,
            PhaseId = "setup",
            Seats = Enumerable.Range(1, playerCount)
                .Select(seatNumber =>
                {
                    var player = seatNumber <= scenarioData.Players.Players.Count
                        ? scenarioData.Players.Players[seatNumber - 1]
                        : null;
                    var seatAssignments = assignmentsBySeat[seatNumber];
                    return new GameSeatState
                    {
                        SeatNumber = seatNumber,
                        PlayerId = player?.Id ?? $"seat-{seatNumber}",
                        PlayerName = player?.Name ?? $"Player {seatNumber}",
                        IsAi = player?.IsAi ?? false,
                        ForceIds = seatAssignments.Select(assignment => assignment.ForceId).ToList(),
                        TeamIds = seatAssignments
                            .Select(assignment => assignment.TeamId)
                            .Where(teamId => !string.IsNullOrWhiteSpace(teamId))
                            .Distinct(StringComparer.Ordinal)
                            .ToList()
                    };
                })
                .ToList(),
            Forces = scenarioData.Players.Forces
                .Select(force =>
                {
                    forceSetups.TryGetValue(force.Id, out var setup);
                    assignmentsByForce.TryGetValue(force.Id, out var assignment);
                    return new GameForceState
                    {
                        Id = force.Id,
                        Name = force.Name,
                        Color = force.Color,
                        IsActive = setup?.IsActive ?? false,
                        SeatNumber = assignment?.SeatNumber,
                        TeamId = assignment?.TeamId ?? string.Empty,
                        HomeStarId = setup?.HomeStarId ?? string.Empty,
                        StartingShips = setup?.StartingShips ?? 0
                    };
                })
                .ToList(),
            Stars = scenarioData.Galaxy.Stars
                .Select(star =>
                {
                    var setup = activeSetups.Find(candidate => candidate.HomeStarId == star.Id);
                    var starState = new GameStarState
                    {
                        Id = star.Id,
                        Name = star.Name,
                        HasPopulation = star.HasPopulation,
                        HasResources = star.HasResources,
                        IsHomeStar = star.IsHomeStar,
                        HomeForceId = setup?.ForceId ?? string.Empty,
                        ControllerForceId = setup?.ForceId ?? string.Empty
                    };
                    if (setup?.StartingShips > 0)
                    {
                        starState.ShipStacks.Add(new ShipStackState
                        {
                            ForceId = setup.ForceId,
                            ShipCount = setup.StartingShips
                        });
                    }

                    return starState;
                })
                .ToList(),
            RulePolicies =
            [
                ToRulePolicy("combat", scenarioData.Rules.Combat),
                ToRulePolicy("production", scenarioData.Rules.Production),
                ToRulePolicy("movement", scenarioData.Rules.Movement),
                ToRulePolicy("victory", scenarioData.Rules.Victory)
            ]
        };

        foreach (var (asset, forceId) in startingAssets)
        {
            var star = state.Stars.Find(candidate => candidate.Id == asset.StarId)!;
            var stack = star.ShipStacks.Find(candidate => candidate.ForceId == forceId);
            if (stack == null)
            {
                star.ShipStacks.Add(new ShipStackState { ForceId = forceId, ShipCount = asset.ShipCount });
            }
            else
            {
                stack.ShipCount += asset.ShipCount;
            }
        }

        return state;
    }

    private static GameRulePolicyState ToRulePolicy(string category, RuleDefinition rule)
    {
        return new GameRulePolicyState
        {
            Category = category,
            Id = rule.Id,
            Type = rule.Type
        };
    }
}
