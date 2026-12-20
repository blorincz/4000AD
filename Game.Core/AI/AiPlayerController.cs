namespace Game.Engine;

public sealed record AiMove(string StrategyId, string Description);

public sealed class AiPlayerController
{
    private readonly Random _random;

    public AiPlayerController()
        : this(Random.Shared)
    {
    }

    public AiPlayerController(Random random)
    {
        _random = random ?? throw new ArgumentNullException(nameof(random));
    }

    public AiMove PlayOneAction(GameSession session)
    {
        var state = session.State;
        var seatNumber = state.CurrentSeatNumber
            ?? throw new GameActionException("There is no current AI seat.");
        var seat = state.Seats.Find(candidate => candidate.SeatNumber == seatNumber)
            ?? throw new GameActionException($"Unknown seat {seatNumber}.");
        if (!seat.IsAi)
        {
            throw new GameActionException($"Seat {seatNumber} is not controlled by an AI.");
        }

        var strategyId = string.IsNullOrWhiteSpace(seat.StrategyId)
            ? AiStrategyIds.Random
            : seat.StrategyId.ToLowerInvariant();
        if (!AiStrategyIds.IsValid(strategyId))
        {
            throw new GameActionException($"Unknown AI strategy '{seat.StrategyId}'.");
        }

        if (state.PhaseId == "surrender-placement")
        {
            return PlaceSurrenderedFleet(session, strategyId);
        }

        if (state.PhaseId != "movement")
        {
            throw new GameActionException($"AI cannot act during phase '{state.PhaseId}'.");
        }

        var force = FindForce(state, state.CurrentForceId);
        var diceBattle = session.GetPendingDiceBattle();
        if (diceBattle != null)
        {
            return ResolveDiceBattle(session, force, strategyId, diceBattle);
        }

        var blockedArrival = session.GetCombatBlockedArrivals().FirstOrDefault();
        if (blockedArrival != null)
        {
            var redirect = ChooseSafeRedirect(session, force, strategyId, blockedArrival.JourneyId);
            if (redirect != null)
            {
                session.RedirectBlockedArrival(blockedArrival.JourneyId, redirect.StarId);
                return new AiMove(
                    strategyId,
                    $"redirects {blockedArrival.JourneyId} to {redirect.StarName}");
            }
        }

        var undeclaredJourney = session.GetUndeclaredWarpJourneyDecisions().FirstOrDefault();
        if (undeclaredJourney != null)
        {
            return ResolveUndeclaredJourney(session, force, strategyId, undeclaredJourney);
        }

        var move = ChooseDeparture(session, force, strategyId);
        if (move != null)
        {
            if (state.AllowUndeclaredWarpDestinations)
            {
                session.LaunchUndeclaredWarpJourney(move.Departure, move.ShipCount);
                return new AiMove(
                    strategyId,
                    $"sends {move.ShipCount} ships from {move.Departure.OriginStarName} into hyperspace");
            }

            session.Depart(move.Departure, move.Destination.StarId, move.ShipCount);
            return new AiMove(
                strategyId,
                $"sends {move.ShipCount} ships from {move.Departure.OriginStarName} " +
                $"to {move.Destination.StarName}");
        }

        session.FinishCurrentForceTurn();
        return new AiMove(strategyId, $"finishes {force.Name}'s movement");
    }

    private AiMove ResolveUndeclaredJourney(
        GameSession session,
        GameForceState force,
        string strategyId,
        UndeclaredWarpJourneyOption journey)
    {
        var currentDestinations = session.GetUndeclaredWarpJourneyDestinations(
            journey.JourneyId,
            journey.HyperspaceLevel);
        var currentScore = GetBestArrivalScore(
            session.State,
            force,
            strategyId,
            currentDestinations,
            journey.ShipCount);
        var shouldContinue = false;
        if (!journey.MustArrive && journey.HyperspaceLevel < GameSession.MaximumHyperspaceLevel)
        {
            var nextDestinations = session.GetUndeclaredWarpJourneyDestinations(
                journey.JourneyId,
                journey.HyperspaceLevel + 1);
            if (currentDestinations.Count == 0)
            {
                shouldContinue = true;
            }
            else if (nextDestinations.Count > 0)
            {
                shouldContinue = strategyId == AiStrategyIds.Random
                    ? _random.Next(2) == 0
                    : GetBestArrivalScore(
                          session.State,
                          force,
                          strategyId,
                          nextDestinations,
                          journey.ShipCount)
                      + GetStrategyProfile(strategyId).WarpContinuationBias
                      > currentScore;
            }
        }

        if (shouldContinue)
        {
            session.ContinueUndeclaredWarpJourney(journey.JourneyId);
            return new AiMove(
                strategyId,
                $"continues {journey.JourneyId} to hyperspace level {journey.HyperspaceLevel + 1}");
        }

        var destination = strategyId == AiStrategyIds.Random
            ? currentDestinations[_random.Next(currentDestinations.Count)]
            : currentDestinations
                .OrderByDescending(option =>
                    ScoreDestination(
                        session.State,
                        force,
                        strategyId,
                        option.StarId,
                        journey.ShipCount,
                        option.TravelTimeTurns)
                    - Math.Max(
                        0,
                        GetOpposingShips(session.State, option.StarId, force) - journey.ShipCount + 1) * 100)
                .ThenBy(option => option.StarName, StringComparer.OrdinalIgnoreCase)
                .First();
        session.ArriveUndeclaredWarpJourney(journey.JourneyId, destination.StarId);
        return new AiMove(
            strategyId,
            $"emerges {journey.JourneyId} from hyperspace at {destination.StarName}");
    }

    private AiMove ResolveDiceBattle(
        GameSession session,
        GameForceState force,
        string strategyId,
        DiceBattleOption battle)
    {
        var shouldRetreat = battle.RetreatDestinations.Count > 0
            && strategyId switch
            {
                AiStrategyIds.Random => _random.Next(2) == 0,
                AiStrategyIds.Aggressive or AiStrategyIds.Expansionist => false,
                AiStrategyIds.Defensive => battle.AttackingShipCount <= battle.DefendingShipCount,
                _ => battle.AttackingShipCount * 4 < battle.DefendingShipCount * 3
            };
        if (!shouldRetreat)
        {
            session.ContinueDiceBattle();
            return new AiMove(
                strategyId,
                $"continues the battle at {battle.DestinationStarName} after round {battle.RoundNumber}");
        }

        var destination = strategyId == AiStrategyIds.Random
            ? battle.RetreatDestinations[_random.Next(battle.RetreatDestinations.Count)]
            : battle.RetreatDestinations
                .OrderByDescending(option =>
                    ScoreDestination(
                        session.State,
                        force,
                        strategyId,
                        option.StarId,
                        battle.AttackingShipCount,
                        option.TravelTimeTurns))
                .ThenBy(option => option.StarName, StringComparer.OrdinalIgnoreCase)
                .First();
        session.RetreatFromDiceBattle(destination.StarId);
        return new AiMove(
            strategyId,
            $"retreats from the battle at {battle.DestinationStarName} to {destination.StarName}");
    }

    private static int GetBestArrivalScore(
        GameState state,
        GameForceState force,
        string strategyId,
        IReadOnlyList<DestinationOption> destinations,
        int shipCount)
    {
        if (destinations.Count == 0)
        {
            return int.MinValue;
        }

        return destinations.Max(option =>
            ScoreDestination(
                state,
                force,
                strategyId,
                option.StarId,
                shipCount,
                option.TravelTimeTurns)
            - Math.Max(0, GetOpposingShips(state, option.StarId, force) - shipCount + 1) * 100);
    }

    private AiMove PlaceSurrenderedFleet(GameSession session, string strategyId)
    {
        var journey = session.GetPendingSurrenderJourneys().FirstOrDefault()
            ?? throw new GameActionException("There is no eliminated fleet awaiting placement.");
        var destinations = session.GetSurrenderDestinations();
        var destination = destinations
            .OrderBy(option => option.StarName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (destination.Count == 0)
        {
            throw new GameActionException("There are no stars available for surrender placement.");
        }

        var selectedDestination = strategyId == AiStrategyIds.Random
            ? destination[_random.Next(destination.Count)]
            : destination
                .OrderByDescending(option =>
                    ScoreDestination(
                        session.State,
                        null,
                        strategyId,
                        option.StarId,
                        journey.ShipCount,
                        option.TravelTimeTurns))
                .First();

        session.PlaceSurrenderedJourney(journey.JourneyId, selectedDestination.StarId);
        return new AiMove(
            strategyId,
            $"places surrendered fleet {journey.JourneyId} at {selectedDestination.StarName}");
    }

    private DestinationOption? ChooseSafeRedirect(
        GameSession session,
        GameForceState force,
        string strategyId,
        string journeyId)
    {
        var journey = session.State.WarpJourneys.Find(candidate => candidate.Id == journeyId)
            ?? throw new GameActionException($"Unknown warp journey '{journeyId}'.");
        var shipCount = journey.ShipStacks.Sum(stack => stack.ShipCount);
        var safeAlternatives = session.GetBlockedArrivalAlternatives(journeyId)
            .Where(option => GetOpposingShips(session.State, option.StarId, force) < shipCount)
            .ToList();
        if (strategyId == AiStrategyIds.Random)
        {
            return safeAlternatives.Count == 0
                ? null
                : safeAlternatives[_random.Next(safeAlternatives.Count)];
        }

        return safeAlternatives
            .OrderByDescending(option =>
                ScoreDestination(
                    session.State,
                    force,
                    strategyId,
                    option.StarId,
                    shipCount,
                    option.TravelTimeTurns))
            .ThenBy(option => option.TravelTimeTurns)
            .ThenBy(option => option.StarName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private DepartureChoice? ChooseDeparture(
        GameSession session,
        GameForceState force,
        string strategyId)
    {
        var choices = new List<DepartureChoice>();
        foreach (var departure in session.GetAvailableDepartures())
        {
            foreach (var destination in session.GetValidDestinations(departure.OriginStarId))
            {
                var opposingShips = GetOpposingShips(session.State, destination.StarId, force);
                if (opposingShips >= departure.ShipsAvailable)
                {
                    continue;
                }

                var shipCount = GetShipsToSend(
                    session.State,
                    force,
                    departure,
                    destination,
                    strategyId,
                    opposingShips);
                if (shipCount > departure.ShipsAvailable)
                {
                    continue;
                }

                var score = ScoreDestination(
                    session.State,
                    force,
                    strategyId,
                    destination.StarId,
                    shipCount,
                    destination.TravelTimeTurns);
                score -= destination.TravelTimeTurns * 2;
                score += ScoreHomeDefense(
                    session.State,
                    force,
                    departure,
                    destination,
                    shipCount,
                    strategyId);
                if (opposingShips == 0
                    && session.State.Stars.Find(star => star.Id == destination.StarId) is { } target
                    && target.ShipStacks.Any(stack =>
                        stack.ShipCount > 0
                        && IsAllied(FindForce(session.State, stack.ForceId), force)))
                {
                    score -= 20;
                }

                var origin = session.State.Stars.Find(star => star.Id == departure.OriginStarId);
                if (origin?.HomeForceId == force.Id
                    && departure.ShipsAvailable - shipCount == 0
                    && strategyId != AiStrategyIds.Aggressive)
                {
                    score -= 35;
                }

                choices.Add(new DepartureChoice(departure, destination, shipCount, score));
            }
        }

        if (strategyId == AiStrategyIds.Random)
        {
            if (choices.Count == 0)
            {
                return null;
            }

            var bestScore = choices.Max(choice => choice.Score);
            var prioritizedChoices = choices
                .Where(choice => choice.Score >= bestScore - 12)
                .ToList();
            return prioritizedChoices[_random.Next(prioritizedChoices.Count)];
        }

        return choices
            .OrderByDescending(choice => choice.Score)
            .ThenBy(choice => choice.Destination.TravelTimeTurns)
            .ThenBy(choice => choice.Destination.StarName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(choice => choice.Departure.OriginStarName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private int GetShipsToSend(
        GameState state,
        GameForceState force,
        DepartureOption departure,
        DestinationOption destination,
        string strategyId,
        int opposingShips)
    {
        var isHomeOrigin = state.Stars.Find(star => star.Id == departure.OriginStarId)?.HomeForceId == force.Id;
        var reserve = isHomeOrigin
            ? GetHomeReserve(state, force, departure, strategyId)
            : 1;
        var availableAfterReserve = Math.Max(1, departure.ShipsAvailable - reserve);

        if (IsEnemyHome(state, destination.StarId, force))
        {
            return Math.Max(opposingShips + 1, availableAfterReserve);
        }

        if (opposingShips > 0)
        {
            return opposingShips + 1;
        }

        if (strategyId == AiStrategyIds.Random)
        {
            return _random.Next(1, availableAfterReserve + 1);
        }

        return strategyId switch
        {
            AiStrategyIds.Defensive => Math.Min(2, availableAfterReserve),
            _ => 1
        };
    }

    private static int ScoreDestination(
        GameState state,
        GameForceState? force,
        string strategyId,
        string starId,
        int shipCount,
        int travelTimeTurns)
    {
        var star = state.Stars.Find(candidate => candidate.Id == starId);
        if (star == null)
        {
            return int.MinValue;
        }

        var value = 0;
        var strategy = GetStrategyProfile(strategyId);
        var isOwnHome = force != null && star.HomeForceId == force.Id;
        var isEnemyHome = force != null && IsEnemyHome(state, star.Id, force);
        var opposingShips = force == null ? 0 : GetOpposingShips(state, star.Id, force);
        var alliedShips = force == null
            ? 0
            : star.ShipStacks
                .Where(stack => IsAllied(FindForce(state, stack.ForceId), force))
                .Sum(stack => stack.ShipCount);

        value += star.HasPopulation ? 12 : 0;
        value += star.HasResources ? 12 : 0;
        value += star.IsHomeStar ? 8 : 0;
        if (force != null)
        {
            var reinforcementGain = GetReinforcementGain(state, force, star);
            var planningCycles = Math.Clamp(4 - travelTimeTurns, 1, 3);
            value += reinforcementGain * strategy.ReinforcementValue * planningCycles;
        }

        if (opposingShips > 0)
        {
            value += strategyId switch
            {
                AiStrategyIds.Aggressive => 32,
                AiStrategyIds.Defensive => 8,
                AiStrategyIds.Expansionist => 6,
                _ => 20
            };
        }

        if (isEnemyHome)
        {
            value += strategy.EnemyHomeAttackBonus;
        }

        if (isOwnHome && opposingShips > 0)
        {
            value += strategy.HomeRecoveryBonus;
        }
        else if (isEnemyHome && alliedShips > 0 && opposingShips == 0)
        {
            value -= 300;
        }
        else if (alliedShips > 0 && opposingShips == 0)
        {
            value -= 12;
        }

        if (force == null)
        {
            value += star.ShipStacks.Count == 0 ? 10 : 0;
        }
        else
        {
            value -= Math.Max(0, shipCount - 1) / (isEnemyHome ? 20 : 3);
        }

        return value;
    }

    private static int ScoreHomeDefense(
        GameState state,
        GameForceState force,
        DepartureOption departure,
        DestinationOption destination,
        int shipCount,
        string strategyId)
    {
        var homeStar = state.Stars.Find(star => star.Id == force.HomeStarId);
        if (homeStar == null)
        {
            return 0;
        }

        var strategy = GetStrategyProfile(strategyId);
        var friendlyShips = GetAlliedShipsAt(state, homeStar.Id, force);
        if (departure.OriginStarId == homeStar.Id)
        {
            friendlyShips -= shipCount;
        }

        if (destination.StarId == homeStar.Id && destination.TravelTimeTurns <= 2)
        {
            friendlyShips += shipCount;
        }

        var stationedOpponents = GetOpposingShips(state, homeStar.Id, force);
        var incomingOpponents = GetIncomingShips(state, homeStar.Id, force, allied: false);
        if (destination.StarId == homeStar.Id && shipCount > stationedOpponents)
        {
            stationedOpponents = 0;
        }

        var expectedDefenders = Math.Max(0, friendlyShips)
            + GetIncomingShips(state, homeStar.Id, force, allied: true)
            + GetUpcomingReinforcements(state, force);
        var expectedThreat = stationedOpponents + incomingOpponents;
        var requiredDefenders = Math.Max(strategy.MinimumHomeGarrison, expectedThreat + 1);
        var deficit = Math.Max(0, requiredDefenders - expectedDefenders);
        return -deficit * strategy.HomeDefenseWeight;
    }

    private static int GetHomeReserve(
        GameState state,
        GameForceState force,
        DepartureOption departure,
        string strategyId)
    {
        var homeStar = state.Stars.Find(star => star.Id == force.HomeStarId);
        if (homeStar == null)
        {
            return 1;
        }

        var strategy = GetStrategyProfile(strategyId);
        var alliedShipsAtHome = GetAlliedShipsAt(state, homeStar.Id, force);
        var shipsFromOtherAllies = Math.Max(0, alliedShipsAtHome - departure.ShipsAvailable);
        var incomingAllies = GetIncomingShips(state, homeStar.Id, force, allied: true);
        var upcomingReinforcements = GetUpcomingReinforcements(state, force);
        var enemyShips = GetOpposingShips(state, homeStar.Id, force)
            + GetIncomingShips(state, homeStar.Id, force, allied: false);
        var requiredDefenders = Math.Max(strategy.MinimumHomeGarrison, enemyShips + 1);
        var support = shipsFromOtherAllies + incomingAllies + upcomingReinforcements;
        return Math.Clamp(
            requiredDefenders - support,
            0,
            Math.Max(0, departure.ShipsAvailable - 1));
    }

    private static int GetUpcomingReinforcements(GameState state, GameForceState force)
    {
        if (state.TurnNumber <= 0)
        {
            return 0;
        }

        var homeStar = state.Stars.Find(star => star.Id == force.HomeStarId);
        if (homeStar == null || !IsHomeStarHeld(state, force, homeStar))
        {
            return 0;
        }

        var turnsUntilNextAward = state.TurnNumber % 2 == 0 ? 2 : 1;
        var earliestEnemyArrival = state.WarpJourneys
            .Where(journey =>
                journey.DestinationStarId == homeStar.Id
                && !IsAllied(FindForce(state, journey.OwnerForceId), force))
            .Select(journey => journey.TravelTimeTurns - journey.HyperspaceLevel)
            .DefaultIfEmpty(int.MaxValue)
            .Min();
        return earliestEnemyArrival <= turnsUntilNextAward
            ? 0
            : GetReinforcementIncome(state, force);
    }

    private static int GetIncomingShips(
        GameState state,
        string destinationStarId,
        GameForceState force,
        bool allied)
    {
        return state.WarpJourneys
            .Where(journey =>
            {
                if (journey.DestinationStarId != destinationStarId
                    || journey.TravelTimeTurns - journey.HyperspaceLevel > 2)
                {
                    return false;
                }

                var owner = FindForce(state, journey.OwnerForceId);
                return !owner.IsEliminated && IsAllied(owner, force) == allied;
            })
            .Sum(journey => journey.ShipStacks.Sum(stack => stack.ShipCount));
    }

    private static int GetAlliedShipsAt(GameState state, string starId, GameForceState force)
    {
        var star = state.Stars.Find(candidate => candidate.Id == starId);
        return star?.ShipStacks
            .Where(stack => stack.ShipCount > 0 && IsAllied(FindForce(state, stack.ForceId), force))
            .Sum(stack => stack.ShipCount) ?? 0;
    }

    private static int GetReinforcementGain(GameState state, GameForceState force, GameStarState destination)
    {
        var alreadyOccupied = destination.ShipStacks.Any(stack =>
            stack.ForceId == force.Id && stack.ShipCount > 0);
        if (alreadyOccupied)
        {
            return 0;
        }

        var currentIncome = GetReinforcementIncome(state, force);
        var population = 0;
        var materials = 0;
        var homeStar = state.Stars.Find(star => star.Id == force.HomeStarId);
        if (homeStar != null && IsHomeStarHeld(state, force, homeStar))
        {
            population++;
            materials++;
        }

        foreach (var star in state.Stars)
        {
            if (star.Id == force.HomeStarId
                || !star.ShipStacks.Any(stack => stack.ForceId == force.Id && stack.ShipCount > 0))
            {
                continue;
            }

            population += star.HasPopulation ? 1 : 0;
            materials += star.HasResources ? 1 : 0;
        }

        if (destination.Id == force.HomeStarId)
        {
            if (homeStar == null || IsHomeStarHeld(state, force, homeStar))
            {
                return 0;
            }

            population++;
            materials++;
        }
        else
        {
            population += destination.HasPopulation ? 1 : 0;
            materials += destination.HasResources ? 1 : 0;
        }

        return Math.Max(0, Math.Min(population, materials) - currentIncome);
    }

    private static int GetReinforcementIncome(GameState state, GameForceState force)
    {
        var population = 0;
        var materials = 0;
        var homeStar = state.Stars.Find(star => star.Id == force.HomeStarId);
        if (homeStar != null && IsHomeStarHeld(state, force, homeStar))
        {
            population++;
            materials++;
        }

        foreach (var star in state.Stars)
        {
            if (star.Id == force.HomeStarId
                || !star.ShipStacks.Any(stack => stack.ForceId == force.Id && stack.ShipCount > 0))
            {
                continue;
            }

            population += star.HasPopulation ? 1 : 0;
            materials += star.HasResources ? 1 : 0;
        }

        return Math.Min(population, materials);
    }

    private static bool IsHomeStarHeld(GameState state, GameForceState force, GameStarState homeStar) =>
        string.IsNullOrWhiteSpace(homeStar.ControllerForceId)
        || IsAllied(FindForce(state, homeStar.ControllerForceId), force);

    private static AiStrategyProfile GetStrategyProfile(string strategyId) =>
        strategyId switch
        {
            AiStrategyIds.Aggressive => new(1, 6, 8, 150, 500, -30),
            AiStrategyIds.Defensive => new(8, 38, 18, 400, 300, -5),
            AiStrategyIds.Expansionist => new(2, 10, 50, 180, 400, 35),
            AiStrategyIds.Random => new(3, 18, 24, 250, 450, 0),
            _ => new(4, 24, 30, 300, 375, 12)
        };

    private sealed record AiStrategyProfile(
        int MinimumHomeGarrison,
        int HomeDefenseWeight,
        int ReinforcementValue,
        int HomeRecoveryBonus,
        int EnemyHomeAttackBonus,
        int WarpContinuationBias);

    private static int GetOpposingShips(GameState state, string starId, GameForceState force)
    {
        var star = state.Stars.Find(candidate => candidate.Id == starId);
        return star?.ShipStacks
            .Where(stack =>
            {
                var otherForce = FindForce(state, stack.ForceId);
                return stack.ShipCount > 0 && !otherForce.IsEliminated && !IsAllied(otherForce, force);
            })
            .Sum(stack => stack.ShipCount) ?? 0;
    }

    private static bool IsEnemyHome(GameState state, string starId, GameForceState force)
    {
        var star = state.Stars.Find(candidate => candidate.Id == starId);
        if (star == null || string.IsNullOrWhiteSpace(star.HomeForceId))
        {
            return false;
        }

        var homeForce = FindForce(state, star.HomeForceId);
        return homeForce.IsActive
            && !homeForce.IsEliminated
            && !IsAllied(homeForce, force);
    }

    private static bool IsAllied(GameForceState first, GameForceState second)
    {
        if (first.Id == second.Id
            || (first.SeatNumber.HasValue && first.SeatNumber == second.SeatNumber))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(first.TeamId)
            && !string.IsNullOrWhiteSpace(second.TeamId)
            && string.Equals(first.TeamId, second.TeamId, StringComparison.Ordinal);
    }

    private static GameForceState FindForce(GameState state, string forceId) =>
        state.Forces.Find(force => force.Id == forceId)
        ?? throw new GameActionException($"Unknown force '{forceId}'.");

    private sealed record DepartureChoice(
        DepartureOption Departure,
        DestinationOption Destination,
        int ShipCount,
        int Score);
}
