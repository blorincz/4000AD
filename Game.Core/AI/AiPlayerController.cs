namespace Game.Engine;

public sealed record AiMove(string StrategyId, string Description);

public sealed class AiPlayerController
{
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
            ? AiStrategyIds.Balanced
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

        var move = ChooseDeparture(session, force, strategyId);
        if (move != null)
        {
            session.Depart(move.Departure, move.Destination.StarId, move.ShipCount);
            return new AiMove(
                strategyId,
                $"sends {move.ShipCount} ships from {move.Departure.OriginStarName} " +
                $"to {move.Destination.StarName}");
        }

        session.FinishCurrentForceTurn();
        return new AiMove(strategyId, $"finishes {force.Name}'s movement");
    }

    private static AiMove PlaceSurrenderedFleet(GameSession session, string strategyId)
    {
        var journey = session.GetPendingSurrenderJourneys().FirstOrDefault()
            ?? throw new GameActionException("There is no eliminated fleet awaiting placement.");
        var destinations = session.GetSurrenderDestinations();
        var destination = destinations
            .OrderByDescending(option =>
                ScoreDestination(session.State, null, strategyId, option.StarId, journey.ShipCount))
            .ThenBy(option => option.StarName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault()
            ?? throw new GameActionException("There are no stars available for surrender placement.");

        session.PlaceSurrenderedJourney(journey.JourneyId, destination.StarId);
        return new AiMove(
            strategyId,
            $"places surrendered fleet {journey.JourneyId} at {destination.StarName}");
    }

    private static DestinationOption? ChooseSafeRedirect(
        GameSession session,
        GameForceState force,
        string strategyId,
        string journeyId)
    {
        var journey = session.State.WarpJourneys.Find(candidate => candidate.Id == journeyId)
            ?? throw new GameActionException($"Unknown warp journey '{journeyId}'.");
        var shipCount = journey.ShipStacks.Sum(stack => stack.ShipCount);
        return session.GetBlockedArrivalAlternatives(journeyId)
            .Where(option => GetOpposingShips(session.State, option.StarId, force) < shipCount)
            .OrderByDescending(option =>
                ScoreDestination(session.State, force, strategyId, option.StarId, shipCount))
            .ThenBy(option => option.TravelTimeTurns)
            .ThenBy(option => option.StarName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private static DepartureChoice? ChooseDeparture(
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

                var shipCount = opposingShips > 0
                    ? opposingShips + 1
                    : GetShipsToSend(session.State, force, departure, destination, strategyId);
                if (shipCount > departure.ShipsAvailable)
                {
                    continue;
                }

                var score = ScoreDestination(
                    session.State,
                    force,
                    strategyId,
                    destination.StarId,
                    shipCount);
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

        return choices
            .OrderByDescending(choice => choice.Score)
            .ThenBy(choice => choice.Destination.TravelTimeTurns)
            .ThenBy(choice => choice.Destination.StarName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(choice => choice.Departure.OriginStarName, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    private static int GetShipsToSend(
        GameState state,
        GameForceState force,
        DepartureOption departure,
        DestinationOption destination,
        string strategyId)
    {
        var isHomeOrigin = state.Stars.Find(star => star.Id == departure.OriginStarId)?.HomeForceId == force.Id;
        var reserve = isHomeOrigin
            ? strategyId switch
            {
                AiStrategyIds.Aggressive => 2,
                AiStrategyIds.Defensive => 8,
                AiStrategyIds.Expansionist => 5,
                _ => 4
            }
            : 1;
        var availableAfterReserve = Math.Max(1, departure.ShipsAvailable - reserve);

        return strategyId switch
        {
            AiStrategyIds.Aggressive when IsEnemyHome(state, destination.StarId, force) =>
                availableAfterReserve,
            AiStrategyIds.Defensive => Math.Min(2, availableAfterReserve),
            AiStrategyIds.Balanced when IsEnemyHome(state, destination.StarId, force) =>
                Math.Min(3, availableAfterReserve),
            _ => 1
        };
    }

    private static int ScoreDestination(
        GameState state,
        GameForceState? force,
        string strategyId,
        string starId,
        int shipCount)
    {
        var star = state.Stars.Find(candidate => candidate.Id == starId);
        if (star == null)
        {
            return int.MinValue;
        }

        var value = 0;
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
            value += strategyId switch
            {
                AiStrategyIds.Aggressive => 70,
                AiStrategyIds.Defensive => 15,
                AiStrategyIds.Expansionist => 24,
                _ => 45
            };
        }

        if (isOwnHome)
        {
            value += opposingShips > 0 || alliedShips == 0
                ? 75
                : 12;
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
            value -= Math.Max(0, shipCount - 1) / 3;
        }

        return value;
    }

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

        return !IsAllied(FindForce(state, star.HomeForceId), force);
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
