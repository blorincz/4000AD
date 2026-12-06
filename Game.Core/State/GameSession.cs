using System.Linq;
using Game.Scenarios;

namespace Game.Engine;

public sealed record DepartureOption(
    string ForceId,
    string OriginStarId,
    string OriginStarName,
    int ShipsAvailable,
    int WarpNumber);

public sealed record DestinationOption(string StarId, string StarName, int TravelTimeTurns);

public sealed record BlockedArrivalOption(string JourneyId, string DestinationStarName);

public sealed class GameSession
{
    private const int WarpSlotsPerForce = 2;
    private const int MaximumHyperspaceLevel = 7;
    private readonly ScenarioData _scenario;
    private readonly GameState _state;
    private bool _started;

    public GameSession(ScenarioData scenario, GameState state)
    {
        _scenario = scenario;
        _state = state;
    }

    public GameState State => _state;
    public bool IsRunning => _state.PhaseId == "movement";

    public string CurrentTurnLabel
    {
        get
        {
            if (!IsRunning || _state.CurrentSeatNumber is not int seatNumber)
            {
                return "No active turn.";
            }

            var seat = FindSeat(seatNumber);
            var force = FindForce(_state.CurrentForceId);
            var teamLabel = seat.TeamIds.Count > 0
                ? string.Join("/", seat.TeamIds)
                : "independents";
            return $"Turn {_state.TurnNumber} — Seat {seat.SeatNumber}, {seat.PlayerName}, " +
                   $"{teamLabel} — {force.Name}";
        }
    }

    public void Start()
    {
        if (_started)
        {
            throw new InvalidOperationException("This game session has already started.");
        }

        if (_state.Seats.Count == 0)
        {
            throw new InvalidOperationException("A game session requires at least one seat.");
        }

        _started = true;
        _state.TurnNumber = 1;
        _state.PhaseId = "movement";
        _state.CurrentSeatNumber = 1;
        _state.CurrentForceIndex = -1;
        _state.CurrentForceId = string.Empty;
        RecordEvent("turn-started", $"Turn 1 begins for {DescribeSeat(FindSeat(1))}.");
        AdvanceToNextDecision();
    }

    public IReadOnlyList<DepartureOption> GetAvailableDepartures()
    {
        if (!IsRunning || string.IsNullOrWhiteSpace(_state.CurrentForceId))
        {
            return [];
        }

        return GetDeparturesForForce(_state.CurrentForceId, respectTurnLimit: true);
    }

    public IReadOnlyList<DestinationOption> GetValidDestinations(string originStarId)
    {
        if (!IsRunning || string.IsNullOrWhiteSpace(_state.CurrentForceId))
        {
            return [];
        }

        return GetDestinationsForForce(originStarId);
    }

    public IReadOnlyList<BlockedArrivalOption> GetCombatBlockedArrivals()
    {
        if (!IsRunning || string.IsNullOrWhiteSpace(_state.CurrentForceId))
        {
            return [];
        }

        return _state.WarpJourneys
            .Where(journey =>
                journey.OwnerForceId == _state.CurrentForceId
                && journey.IsArrivalBlockedByCombat)
            .Select(journey => new BlockedArrivalOption(
                journey.Id,
                FindStar(journey.DestinationStarId).Name))
            .ToList();
    }

    public IReadOnlyList<DestinationOption> GetBlockedArrivalAlternatives(string journeyId)
    {
        var journey = FindBlockedJourneyForCurrentForce(journeyId);
        var currentDestination = _scenario.Galaxy.Stars.Find(star => star.Id == journey.DestinationStarId)
            ?? throw new InvalidOperationException(
                $"Scenario has no star '{journey.DestinationStarId}' for blocked journey '{journey.Id}'.");

        return _scenario.Galaxy.Stars
            .Where(star =>
                star.Id != currentDestination.Id
                && star.SectorId == currentDestination.SectorId)
            .OrderBy(star => star.Name, StringComparer.OrdinalIgnoreCase)
            .Select(star => new DestinationOption(star.Id, star.Name, journey.TravelTimeTurns))
            .ToList();
    }

    public void RedirectBlockedArrival(string journeyId, string alternateStarId)
    {
        EnsureRunning();
        var journey = FindBlockedJourneyForCurrentForce(journeyId);
        var alternate = GetBlockedArrivalAlternatives(journeyId)
            .FirstOrDefault(candidate => candidate.StarId == alternateStarId);
        if (alternate == null)
        {
            throw new GameActionException(
                "A blocked arrival can only be redirected to another star in the same sector.");
        }

        var previousDestinationName = FindStar(journey.DestinationStarId).Name;
        journey.DestinationStarId = alternate.StarId;
        journey.IsArrivalBlockedByCombat = false;
        RecordEvent(
            "arrival-redirected",
            $"{journey.Id} redirects from the tie at {previousDestinationName} to {alternate.StarName}.",
            journey.OwnerForceId);
        ResolveArrivals(journey.DestinationStarId, [journey]);
        if (FindForce(journey.OwnerForceId).HasDepartedThisTurn)
        {
            AdvanceToNextDecision();
        }
    }

    public string GetPlayerSummary(int seatNumber, int previousEventCount)
    {
        var seat = FindSeat(seatNumber);
        var relevantEvents = _state.Events
            .Skip(previousEventCount)
            .Where(gameEvent => gameEvent.SeatNumber == seatNumber)
            .ToList();
        var lastMove = relevantEvents.LastOrDefault(gameEvent =>
            gameEvent.Type is "departed"
                or "travel"
                or "arrived"
                or "combat-attacker-wins"
                or "combat-tie"
                or "combat-attacker-destroyed"
                or "journey-lost");
        lastMove ??= relevantEvents.LastOrDefault(gameEvent => gameEvent.Type == "force-turn-finished");
        var lines = new List<string>
        {
            $"Player summary — Seat {seat.SeatNumber}, {seat.PlayerName}",
            $"Last move: {lastMove?.Message ?? "No move made."}"
        };

        foreach (var forceId in seat.ForceIds)
        {
            var force = FindForce(forceId);
            var locations = new List<string>();
            foreach (var star in _state.Stars)
            {
                var stack = star.ShipStacks.Find(candidate =>
                    candidate.ForceId == force.Id && candidate.ShipCount > 0);
                if (stack != null)
                {
                    locations.Add($"{star.Name} ({stack.ShipCount} ships)");
                }
            }

            foreach (var journey in _state.WarpJourneys.Where(candidate => candidate.OwnerForceId == force.Id))
            {
                var ships = journey.ShipStacks.Sum(stack => stack.ShipCount);
                locations.Add(
                    $"hyperspace {journey.HyperspaceLevel}/{journey.TravelTimeTurns} to " +
                    $"{FindStar(journey.DestinationStarId).Name} ({ships} ships)");
            }

            lines.Add($"{force.Name}: {(locations.Count == 0 ? "no ships on the board" : string.Join(", ", locations))}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    public void Depart(DepartureOption departure, string destinationStarId, int shipCount)
    {
        EnsureRunning();
        var currentForce = FindForce(_state.CurrentForceId);
        if (!string.Equals(departure.ForceId, currentForce.Id, StringComparison.Ordinal))
        {
            throw new GameActionException("Only the current force may depart during this movement step.");
        }

        var currentDeparture = GetAvailableDepartures()
            .FirstOrDefault(candidate => candidate.OriginStarId == departure.OriginStarId);
        if (currentDeparture == null)
        {
            throw new GameActionException("That origin star is no longer available for departure.");
        }

        var destination = GetValidDestinations(departure.OriginStarId)
            .FirstOrDefault(candidate => candidate.StarId == destinationStarId);
        if (destination == null)
        {
            throw new GameActionException("That star is not a valid destination for this departure.");
        }

        if (shipCount < 1 || shipCount > currentDeparture.ShipsAvailable)
        {
            throw new GameActionException(
                $"Choose a ship count between 1 and {currentDeparture.ShipsAvailable}.");
        }

        var origin = FindStar(currentDeparture.OriginStarId);
        var stack = origin.ShipStacks.Find(candidate => candidate.ForceId == currentForce.Id)
            ?? throw new GameActionException("The selected force has no ships at that star.");

        stack.ShipCount -= shipCount;
        if (stack.ShipCount == 0)
        {
            origin.ShipStacks.Remove(stack);
            UpdateControllerAfterDeparture(origin);
        }

        var journey = new WarpJourneyState
        {
            Id = $"warp-{_state.NextWarpJourneyNumber++}",
            OwnerForceId = currentForce.Id,
            WarpNumber = currentDeparture.WarpNumber,
            OriginStarId = origin.Id,
            DestinationStarId = destination.StarId,
            TravelTimeTurns = destination.TravelTimeTurns,
            HyperspaceLevel = 1,
            LastAdvancedTurnNumber = _state.TurnNumber,
            ShipStacks =
            [
                new ShipStackState
                {
                    ForceId = currentForce.Id,
                    ShipCount = shipCount
                }
            ]
        };
        _state.WarpJourneys.Add(journey);
        currentForce.HasDepartedThisTurn = true;
        RecordEvent(
            "departed",
            $"{currentForce.Name} departs {origin.Name} with {shipCount} ships for {destination.StarName}; " +
            $"warp {journey.WarpNumber} enters hyperspace level 1 of {journey.TravelTimeTurns}.",
            currentForce.Id);

        if (journey.TravelTimeTurns == 1)
        {
            ResolveArrivals(journey.DestinationStarId, [journey]);
        }

        if (GetCombatBlockedArrivals().Count == 0)
        {
            AdvanceToNextDecision();
        }
    }

    public void FinishCurrentForceTurn()
    {
        EnsureRunning();
        var force = FindForce(_state.CurrentForceId);
        force.HasDepartedThisTurn = true;
        RecordEvent("force-turn-finished", $"{force.Name} makes no further departure this turn.", force.Id);
        AdvanceToNextDecision();
    }

    private void AdvanceToNextDecision()
    {
        while (IsRunning)
        {
            var seatNumber = _state.CurrentSeatNumber
                ?? throw new InvalidOperationException("The running game has no active seat.");
            var seat = FindSeat(seatNumber);
            var nextForceIndex = _state.CurrentForceIndex + 1;
            if (nextForceIndex < seat.ForceIds.Count)
            {
                _state.CurrentForceIndex = nextForceIndex;
                _state.CurrentForceId = seat.ForceIds[nextForceIndex];
                BeginForceTurn(FindForce(_state.CurrentForceId));
                if (GetAvailableDepartures().Count > 0 || GetCombatBlockedArrivals().Count > 0)
                {
                    return;
                }

                var force = FindForce(_state.CurrentForceId);
                force.HasDepartedThisTurn = true;
                RecordEvent(
                    "no-departure-available",
                    $"{force.Name} has no legal departure; its movement step is complete.",
                    force.Id);
                continue;
            }

            var isEndOfRound = seatNumber == _state.Seats.Count;
            if (isEndOfRound)
            {
                if (!HasFutureMovement())
                {
                    _state.PhaseId = "stalled";
                    _state.CurrentSeatNumber = null;
                    _state.CurrentForceIndex = -1;
                    _state.CurrentForceId = string.Empty;
                    RecordEvent(
                        "movement-stalled",
                        "No legal departures or advancing warp journeys remain; movement is waiting for additional rules.");
                    return;
                }

                _state.TurnNumber++;
                foreach (var force in _state.Forces)
                {
                    force.HasDepartedThisTurn = false;
                    force.HasWonBattleThisTurn = false;
                }

                _state.CurrentSeatNumber = 1;
                _state.CurrentForceIndex = -1;
                _state.CurrentForceId = string.Empty;
                RecordEvent(
                    "turn-started",
                    $"Turn {_state.TurnNumber} begins for {DescribeSeat(FindSeat(1))}.");
            }
            else
            {
                _state.CurrentSeatNumber = seatNumber + 1;
                _state.CurrentForceIndex = -1;
                _state.CurrentForceId = string.Empty;
                RecordEvent(
                    "turn-started",
                    $"Seat {_state.CurrentSeatNumber} begins its movement steps: " +
                    $"{DescribeSeat(FindSeat(_state.CurrentSeatNumber.Value))}.");
            }
        }
    }

    private void BeginForceTurn(GameForceState force)
    {
        force.HasDepartedThisTurn = false;
        RecordEvent("force-turn-started", $"{force.Name} begins its movement step.", force.Id);
        var alliedForceIds = _state.Forces
            .Where(candidate => candidate.IsActive && AreAllied(force, candidate))
            .Select(candidate => candidate.Id)
            .ToHashSet(StringComparer.Ordinal);
        AdvanceWarpJourneys(alliedForceIds);
    }

    private void AdvanceWarpJourneys(HashSet<string> alliedForceIds)
    {
        var journeys = _state.WarpJourneys
            .Where(journey =>
                alliedForceIds.Contains(journey.OwnerForceId)
                && journey.LastAdvancedTurnNumber < _state.TurnNumber)
            .OrderByDescending(journey => journey.HyperspaceLevel)
            .ThenBy(journey => journey.WarpNumber)
            .ToList();
        var arrivals = new List<WarpJourneyState>();

        foreach (var journey in journeys)
        {
            journey.LastAdvancedTurnNumber = _state.TurnNumber;
            if (journey.IsArrivalBlockedByCombat)
            {
                if (HasOpposingShips(
                        FindStar(journey.DestinationStarId),
                        FindForce(journey.OwnerForceId)))
                {
                    RecordEvent(
                        "arrival-waiting",
                        $"{journey.Id} is waiting at hyperspace level {journey.HyperspaceLevel}; " +
                        "opposing ships now occupy its destination.",
                        journey.OwnerForceId);
                    continue;
                }

                arrivals.Add(journey);
                continue;
            }

            journey.HyperspaceLevel++;
            if (journey.HyperspaceLevel > MaximumHyperspaceLevel)
            {
                _state.WarpJourneys.Remove(journey);
                RecordEvent(
                    "journey-lost",
                    $"{journey.Id} passed hyperspace level {MaximumHyperspaceLevel}; its ships are lost.",
                    journey.OwnerForceId);
                continue;
            }

            RecordEvent(
                "travel",
                $"{journey.Id} advances to hyperspace level {journey.HyperspaceLevel} of {journey.TravelTimeTurns}.",
                journey.OwnerForceId);
            if (journey.HyperspaceLevel >= journey.TravelTimeTurns)
            {
                arrivals.Add(journey);
            }
        }

        foreach (var arrivalsAtStar in arrivals.GroupBy(journey => journey.DestinationStarId))
        {
            var group = arrivalsAtStar.ToList();
            var attackingForce = FindForce(group[0].OwnerForceId);
            group.AddRange(_state.WarpJourneys.Where(journey =>
                journey.IsArrivalBlockedByCombat
                && journey.DestinationStarId == arrivalsAtStar.Key
                && alliedForceIds.Contains(journey.OwnerForceId)
                && AreAllied(FindForce(journey.OwnerForceId), attackingForce)
                && !group.Contains(journey)));
            ResolveArrivals(arrivalsAtStar.Key, group);
        }
    }

    private void ResolveArrivals(string destinationStarId, IReadOnlyList<WarpJourneyState> arrivals)
    {
        var destination = FindStar(destinationStarId);
        var attackingForce = FindForce(arrivals[0].OwnerForceId);
        var attackingShipCount = arrivals.Sum(journey => journey.ShipStacks.Sum(stack => stack.ShipCount));
        var hadShipsBeforeArrival = destination.ShipStacks.Any(stack => stack.ShipCount > 0);
        var defendingStacks = destination.ShipStacks
            .Where(stack =>
                stack.ShipCount > 0
                && !AreAllied(FindForce(stack.ForceId), attackingForce))
            .ToList();
        var defendingShipCount = defendingStacks.Sum(stack => stack.ShipCount);

        if (defendingShipCount > 0 && attackingShipCount == defendingShipCount)
        {
            foreach (var journey in arrivals)
            {
                journey.IsArrivalBlockedByCombat = true;
            }

            RecordEvent(
                "combat-tie",
                $"{attackingShipCount} attacking ships cannot arrive at {destination.Name}; " +
                $"they are tied with {defendingShipCount} defending ships.",
                attackingForce.Id);
            return;
        }

        if (defendingShipCount > attackingShipCount)
        {
            foreach (var journey in arrivals)
            {
                _state.WarpJourneys.Remove(journey);
            }

            RecordEvent(
                "combat-attacker-destroyed",
                $"{defendingShipCount} defending ships destroy the {attackingShipCount} arriving ships at " +
                $"{destination.Name}.",
                attackingForce.Id);
            return;
        }

        if (defendingShipCount > 0)
        {
            foreach (var defendingStack in defendingStacks)
            {
                destination.ShipStacks.Remove(defendingStack);
            }

            foreach (var journey in arrivals)
            {
                FindForce(journey.OwnerForceId).HasDepartedThisTurn = true;
                FindForce(journey.OwnerForceId).HasWonBattleThisTurn = true;
            }

            RecordEvent(
                "combat-attacker-wins",
                $"{attackingShipCount} arriving ships destroy {defendingShipCount} defending ships at " +
                $"{destination.Name}.",
                attackingForce.Id);
        }

        foreach (var journey in arrivals)
        {
            foreach (var arrivingStack in journey.ShipStacks)
            {
                var existingStack = destination.ShipStacks.Find(stack => stack.ForceId == arrivingStack.ForceId);
                if (existingStack == null)
                {
                    destination.ShipStacks.Add(new ShipStackState
                    {
                        ForceId = arrivingStack.ForceId,
                        ShipCount = arrivingStack.ShipCount
                    });
                }
                else
                {
                    existingStack.ShipCount += arrivingStack.ShipCount;
                }
            }

            _state.WarpJourneys.Remove(journey);
        }

        if (defendingShipCount > 0
            || !hadShipsBeforeArrival
            || string.IsNullOrWhiteSpace(destination.ControllerForceId)
            || !AreAllied(FindForce(destination.ControllerForceId), attackingForce))
        {
            destination.ControllerForceId = arrivals[0].ShipStacks[0].ForceId;
        }

        RecordEvent(
            "arrived",
            $"{arrivals.Sum(journey => journey.ShipStacks.Sum(stack => stack.ShipCount))} ships arrive at " +
            $"{destination.Name}.",
            attackingForce.Id);
    }

    private IReadOnlyList<DepartureOption> GetDeparturesForForce(string forceId, bool respectTurnLimit)
    {
        var force = FindForce(forceId);
        if (!force.IsActive
            || (respectTurnLimit && (force.HasDepartedThisTurn || force.HasWonBattleThisTurn))
            || GetAvailableWarpNumber(forceId) is not int warpNumber)
        {
            return [];
        }

        var departures = new List<DepartureOption>();
        foreach (var star in _state.Stars)
        {
            if (!CanDepartFrom(force, star))
            {
                continue;
            }

            var stack = star.ShipStacks.Find(candidate =>
                candidate.ForceId == forceId && candidate.ShipCount > 0);
            if (stack == null || GetDestinationsForForce(star.Id).Count == 0)
            {
                continue;
            }

            departures.Add(new DepartureOption(
                forceId,
                star.Id,
                star.Name,
                stack.ShipCount,
                warpNumber));
        }

        return departures;
    }

    private IReadOnlyList<DestinationOption> GetDestinationsForForce(string originStarId)
    {
        var origin = _scenario.Galaxy.Stars.Find(star => star.Id == originStarId);
        if (origin == null)
        {
            return [];
        }

        return _scenario.Galaxy.Stars
            .Where(star => star.Id != originStarId)
            .Select(star => new
            {
                Star = star,
                Turns = TravelDistanceCalculator.Calculate(_scenario.Galaxy, origin, star)
            })
            .Where(candidate =>
                candidate.Turns is > 0 and <= MaximumHyperspaceLevel)
            .OrderBy(candidate => candidate.Turns)
            .ThenBy(candidate => candidate.Star.Name, StringComparer.OrdinalIgnoreCase)
            .Select(candidate => new DestinationOption(
                candidate.Star.Id,
                candidate.Star.Name,
                checked((int)candidate.Turns)))
            .ToList();
    }

    private bool CanDepartFrom(GameForceState force, GameStarState star)
    {
        if (!string.IsNullOrWhiteSpace(star.ControllerForceId)
            && !AreAllied(FindForce(star.ControllerForceId), force))
        {
            return false;
        }

        return star.ShipStacks.Any(stack =>
            stack.ForceId == force.Id && stack.ShipCount > 0);
    }

    private bool HasOpposingShips(GameStarState star, GameForceState force)
    {
        return star.ShipStacks.Any(stack =>
            stack.ShipCount > 0
            && !AreAllied(FindForce(stack.ForceId), force));
    }

    private static bool AreAllied(GameForceState first, GameForceState second)
    {
        if (first.Id == second.Id)
        {
            return true;
        }

        if (first.SeatNumber.HasValue && first.SeatNumber == second.SeatNumber)
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(first.TeamId)
            && !string.IsNullOrWhiteSpace(second.TeamId)
            && string.Equals(first.TeamId, second.TeamId, StringComparison.Ordinal);
    }

    private int? GetAvailableWarpNumber(string forceId)
    {
        var usedWarpNumbers = _state.WarpJourneys
            .Where(journey => journey.OwnerForceId == forceId)
            .Select(journey => journey.WarpNumber)
            .ToHashSet();

        for (var warpNumber = 1; warpNumber <= WarpSlotsPerForce; warpNumber++)
        {
            if (!usedWarpNumbers.Contains(warpNumber))
            {
                return warpNumber;
            }
        }

        return null;
    }

    private bool HasFutureMovement()
    {
        if (_state.WarpJourneys.Count > 0)
        {
            return true;
        }

        return _state.Forces
            .Where(force => force.IsActive)
            .Any(force => GetDeparturesForForce(force.Id, respectTurnLimit: false).Count > 0);
    }

    private void UpdateControllerAfterDeparture(GameStarState star)
    {
        if (star.ShipStacks.Count > 0)
        {
            star.ControllerForceId = star.ShipStacks[0].ForceId;
        }
        else
        {
            star.ControllerForceId = star.HomeForceId;
        }
    }

    private void EnsureRunning()
    {
        if (!IsRunning)
        {
            throw new GameActionException("There is no active movement step.");
        }
    }

    private GameSeatState FindSeat(int seatNumber)
    {
        return _state.Seats.Find(seat => seat.SeatNumber == seatNumber)
            ?? throw new InvalidOperationException($"Game state has no seat {seatNumber}.");
    }

    private GameForceState FindForce(string forceId)
    {
        return _state.Forces.Find(force => force.Id == forceId)
            ?? throw new InvalidOperationException($"Game state has no force '{forceId}'.");
    }

    private GameStarState FindStar(string starId)
    {
        return _state.Stars.Find(star => star.Id == starId)
            ?? throw new InvalidOperationException($"Game state has no star '{starId}'.");
    }

    private WarpJourneyState FindBlockedJourneyForCurrentForce(string journeyId)
    {
        if (!IsRunning || string.IsNullOrWhiteSpace(_state.CurrentForceId))
        {
            throw new GameActionException("There is no active force movement step.");
        }

        return _state.WarpJourneys.Find(journey =>
                journey.Id == journeyId
                && journey.OwnerForceId == _state.CurrentForceId
                && journey.IsArrivalBlockedByCombat)
            ?? throw new GameActionException("That warp does not have a blocked arrival for the current force.");
    }

    private void RecordEvent(string type, string message, string forceId = "")
    {
        _state.Events.Add(new GameEventState
        {
            Sequence = _state.Events.Count + 1,
            TurnNumber = _state.TurnNumber,
            SeatNumber = _state.CurrentSeatNumber,
            ForceId = forceId,
            Type = type,
            Message = message
        });
    }

    private string DescribeSeat(GameSeatState seat)
    {
        var teams = seat.TeamIds.Count == 0
            ? "independents"
            : $"{string.Join("/", seat.TeamIds)} team";
        return $"Seat {seat.SeatNumber} ({seat.PlayerName}, {teams})";
    }
}
