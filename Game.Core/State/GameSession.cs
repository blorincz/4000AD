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

public sealed record SurrenderPlacementOption(string JourneyId, string DestinationStarName, int ShipCount);

public sealed record UndeclaredWarpJourneyOption(
    string JourneyId,
    string OriginStarName,
    int HyperspaceLevel,
    int ShipCount,
    bool MustArrive);

public sealed class GameSession
{
    private const int WarpSlotsPerForce = 2;
    public const int MaximumHyperspaceLevel = 7;
    private readonly ScenarioData _scenario;
    private readonly GameState _state;
    private bool _started;

    public GameSession(ScenarioData scenario, GameState state)
    {
        _scenario = scenario;
        _state = state;
    }

    public GameState State => _state;
    public bool IsRunning => _state.PhaseId is "movement" or "surrender-placement";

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

    public IReadOnlyList<UndeclaredWarpJourneyOption> GetUndeclaredWarpJourneyDecisions()
    {
        if (!_state.AllowUndeclaredWarpDestinations
            || !IsRunning
            || _state.PhaseId != "movement"
            || string.IsNullOrWhiteSpace(_state.CurrentForceId))
        {
            return [];
        }

        return _state.WarpJourneys
            .Where(journey =>
                journey.OwnerForceId == _state.CurrentForceId
                && journey.IsDestinationUncommitted
                && (journey.LastDecisionTurnNumber < _state.TurnNumber
                    || journey.HyperspaceLevel >= MaximumHyperspaceLevel))
            .OrderBy(journey => journey.WarpNumber)
            .Select(journey => new UndeclaredWarpJourneyOption(
                journey.Id,
                FindStar(journey.OriginStarId).Name,
                journey.HyperspaceLevel,
                journey.ShipStacks.Sum(stack => stack.ShipCount),
                journey.HyperspaceLevel >= MaximumHyperspaceLevel))
            .ToList();
    }

    public IReadOnlyList<DestinationOption> GetUndeclaredWarpJourneyDestinations(
        string journeyId,
        int hyperspaceLevel)
    {
        var journey = FindUndeclaredJourneyForCurrentForce(journeyId);
        if (hyperspaceLevel is < 1 or > MaximumHyperspaceLevel)
        {
            throw new GameActionException(
                $"Hyperspace level must be between 1 and {MaximumHyperspaceLevel}.");
        }

        var destinations = GetDestinationsForForce(journey.OriginStarId);
        var exactLevelDestinations = destinations
            .Where(destination => destination.TravelTimeTurns == hyperspaceLevel)
            .ToList();
        if (exactLevelDestinations.Count > 0 || hyperspaceLevel < MaximumHyperspaceLevel)
        {
            return exactLevelDestinations;
        }

        if (destinations.Count > 0)
        {
            return destinations;
        }

        var origin = FindStar(journey.OriginStarId);
        return [new DestinationOption(origin.Id, origin.Name, 0)];
    }

    public IReadOnlyList<SurrenderPlacementOption> GetPendingSurrenderJourneys()
    {
        if (_state.PhaseId != "surrender-placement")
        {
            return [];
        }

        return _state.WarpJourneys
            .Where(journey => journey.OwnerForceId == _state.PendingEliminationForceId)
            .Select(journey => new SurrenderPlacementOption(
                journey.Id,
                journey.IsDestinationUncommitted
                    ? $"Hyperspace level {journey.HyperspaceLevel} (no destination)"
                    : FindStar(journey.DestinationStarId).Name,
                journey.ShipStacks.Sum(stack => stack.ShipCount)))
            .ToList();
    }

    public IReadOnlyList<DestinationOption> GetSurrenderDestinations()
    {
        if (_state.PhaseId != "surrender-placement")
        {
            return [];
        }

        return _state.Stars
            .OrderBy(star => star.Name, StringComparer.OrdinalIgnoreCase)
            .Select(star => new DestinationOption(star.Id, star.Name, 0))
            .ToList();
    }

    public void PlaceSurrenderedJourney(string journeyId, string destinationStarId)
    {
        if (_state.PhaseId != "surrender-placement")
        {
            throw new GameActionException("There is no eliminated fleet awaiting surrender placement.");
        }

        var journey = _state.WarpJourneys.Find(candidate =>
            candidate.Id == journeyId
            && candidate.OwnerForceId == _state.PendingEliminationForceId)
            ?? throw new GameActionException("That warp is not awaiting surrender placement.");
        var destination = _state.Stars.Find(star => star.Id == destinationStarId)
            ?? throw new GameActionException($"Unknown star '{destinationStarId}'.");

        foreach (var stack in journey.ShipStacks)
        {
            AddShips(destination, stack.ForceId, stack.ShipCount);
        }

        _state.WarpJourneys.Remove(journey);
        ClaimSurrenderedShips(destination, FindActiveOccupant(destination)?.ForceId ?? string.Empty);
        RecordEvent(
            "eliminated-fleet-surrendered",
            $"{journey.Id}'s ships are surrendered at {destination.Name}.",
            journey.OwnerForceId);

        if (_state.WarpJourneys.Any(candidate =>
                candidate.OwnerForceId == _state.PendingEliminationForceId))
        {
            return;
        }

        _state.PendingEliminationForceId = string.Empty;
        _state.PhaseId = "movement";
        CompleteElimination();
        if (IsRunning)
        {
            AdvanceToNextDecision();
        }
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
        AdvanceCurrentForceIfActionsComplete();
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
                or "warp-continued"
                or "warp-arrival-chosen"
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
                locations.Add(journey.IsDestinationUncommitted
                    ? $"hyperspace {journey.HyperspaceLevel}/{MaximumHyperspaceLevel}, destination undeclared " +
                      $"({ships} ships)"
                    : $"hyperspace {journey.HyperspaceLevel}/{journey.TravelTimeTurns} to " +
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
        UpdateVictoryConditions();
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
            AdvanceCurrentForceIfActionsComplete();
        }
    }

    public void LaunchUndeclaredWarpJourney(DepartureOption departure, int shipCount)
    {
        EnsureRunning();
        if (!_state.AllowUndeclaredWarpDestinations)
        {
            throw new GameActionException("Undeclared warp destinations are not enabled for this game.");
        }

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
            TravelTimeTurns = MaximumHyperspaceLevel,
            HyperspaceLevel = 1,
            LastAdvancedTurnNumber = _state.TurnNumber,
            IsDestinationUncommitted = true,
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
        UpdateVictoryConditions();
        RecordEvent(
            "departed",
            $"{currentForce.Name} enters hyperspace from {origin.Name} with {shipCount} ships; " +
            $"warp {journey.WarpNumber} begins at level 1/{MaximumHyperspaceLevel} without a declared destination.",
            currentForce.Id);
        AdvanceCurrentForceIfActionsComplete();
    }

    public void ContinueUndeclaredWarpJourney(string journeyId)
    {
        EnsureRunning();
        var journey = FindUndeclaredJourneyForCurrentForce(journeyId);
        if (!GetUndeclaredWarpJourneyDecisions().Any(option => option.JourneyId == journeyId))
        {
            throw new GameActionException("That warp has already continued or arrived this turn.");
        }

        if (journey.HyperspaceLevel >= MaximumHyperspaceLevel)
        {
            throw new GameActionException(
                $"A warp at level {MaximumHyperspaceLevel} must arrive at a star.");
        }

        journey.HyperspaceLevel++;
        journey.LastDecisionTurnNumber = _state.TurnNumber;
        RecordEvent(
            "warp-continued",
            $"{journey.Id} continues to hyperspace level {journey.HyperspaceLevel}/" +
            $"{MaximumHyperspaceLevel}.",
            journey.OwnerForceId);
        AdvanceCurrentForceIfActionsComplete();
    }

    public void ArriveUndeclaredWarpJourney(string journeyId, string destinationStarId)
    {
        EnsureRunning();
        var journey = FindUndeclaredJourneyForCurrentForce(journeyId);
        if (!GetUndeclaredWarpJourneyDecisions().Any(option => option.JourneyId == journeyId))
        {
            throw new GameActionException("That warp has already continued or arrived this turn.");
        }

        var destination = GetUndeclaredWarpJourneyDestinations(journeyId, journey.HyperspaceLevel)
            .FirstOrDefault(option => option.StarId == destinationStarId);
        if (destination == null)
        {
            throw new GameActionException(
                $"Star '{destinationStarId}' is not a legal destination at hyperspace level " +
                $"{journey.HyperspaceLevel}.");
        }

        journey.DestinationStarId = destination.StarId;
        journey.TravelTimeTurns = destination.TravelTimeTurns > 0
            ? destination.TravelTimeTurns
            : journey.HyperspaceLevel;
        journey.IsDestinationUncommitted = false;
        journey.IsArrivalPendingResolution = true;
        RecordEvent(
            "warp-arrival-chosen",
            $"{journey.Id} emerges from hyperspace level {journey.HyperspaceLevel} at {destination.StarName}.",
            journey.OwnerForceId);
        AdvanceCurrentForceIfActionsComplete();
    }

    public void FinishCurrentForceTurn()
    {
        EnsureRunning();
        if (GetUndeclaredWarpJourneyDecisions().Count > 0)
        {
            throw new GameActionException("Choose an arrival or continue every warp journey before ending the move.");
        }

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
                var force = FindForce(_state.CurrentForceId);
                if (force.IsEliminated)
                {
                    continue;
                }

                BeginForceTurn(force);
                if (GetAvailableDepartures().Count > 0
                    || GetCombatBlockedArrivals().Count > 0
                    || GetUndeclaredWarpJourneyDecisions().Count > 0)
                {
                    return;
                }

                force.HasDepartedThisTurn = true;
                RecordEvent(
                    "no-departure-available",
                    $"{force.Name} has no legal departure; its movement step is complete.",
                    force.Id);
                continue;
            }

            if (CheckEliminationForSeat(seatNumber, _state.TurnNumber))
            {
                return;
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

    private void AwardReinforcements(GameForceState force)
    {
        if (!force.IsActive || force.IsEliminated || string.IsNullOrWhiteSpace(force.HomeStarId))
        {
            return;
        }

        var homeStar = FindStar(force.HomeStarId);
        var homeStarIsHeld = IsHomeStarHeld(force, homeStar);
        var occupiedPopulationStars = 0;
        var occupiedMaterialStars = 0;

        foreach (var star in _state.Stars)
        {
            if (star.Id == force.HomeStarId)
            {
                if (homeStarIsHeld)
                {
                    occupiedPopulationStars++;
                    occupiedMaterialStars++;
                }

                continue;
            }

            if (!star.ShipStacks.Any(stack =>
                    stack.ForceId == force.Id && stack.ShipCount > 0))
            {
                continue;
            }

            if (star.HasPopulation)
            {
                occupiedPopulationStars++;
            }

            if (star.HasResources)
            {
                occupiedMaterialStars++;
            }
        }

        var reinforcementCount = homeStarIsHeld
            ? Math.Min(occupiedPopulationStars, occupiedMaterialStars)
            : 0;
        if (reinforcementCount > 0)
        {
            var homeStack = homeStar.ShipStacks.Find(stack => stack.ForceId == force.Id);
            if (homeStack == null)
            {
                homeStar.ShipStacks.Add(new ShipStackState
                {
                    ForceId = force.Id,
                    ShipCount = reinforcementCount
                });
            }
            else
            {
                homeStack.ShipCount += reinforcementCount;
            }
        }

        var shipWord = reinforcementCount == 1 ? "ship" : "ships";
        var message = homeStarIsHeld
            ? $"{force.Name}: +{reinforcementCount} reinforcement {shipWord} at {homeStar.Name} " +
              $"(population {occupiedPopulationStars}, materials {occupiedMaterialStars})."
            : $"{force.Name}: +0 reinforcement ships at {homeStar.Name} (Home Star lost).";
        RecordEvent("reinforcements-awarded", message, force.Id);
    }

    private void BeginForceTurn(GameForceState force)
    {
        force.HasDepartedThisTurn = false;
        RecordEvent("force-turn-started", $"{force.Name} begins its movement step.", force.Id);
        if (_state.TurnNumber % 2 == 0)
        {
            AwardReinforcements(force);
        }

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
            if (_state.AllowUndeclaredWarpDestinations && journey.IsDestinationUncommitted)
            {
                continue;
            }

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
        var existingOccupant = FindActiveOccupant(destination);
        var hadShipsBeforeArrival = existingOccupant != null;
        ClaimSurrenderedShips(destination, existingOccupant?.ForceId ?? attackingForce.Id);
        var defendingStacks = destination.ShipStacks
            .Where(stack =>
                stack.ShipCount > 0
                && !FindForce(stack.ForceId).IsEliminated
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
                var force = FindForce(journey.OwnerForceId);
                if (!_state.AllowUndeclaredWarpDestinations)
                {
                    force.HasDepartedThisTurn = true;
                }

                force.HasWonBattleThisTurn = true;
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
        UpdateVictoryConditions();
    }

    private IReadOnlyList<DepartureOption> GetDeparturesForForce(string forceId, bool respectTurnLimit)
    {
        var force = FindForce(forceId);
        if (!force.IsActive
            || force.IsEliminated
            || (respectTurnLimit
                && (force.HasDepartedThisTurn
                    || (!_state.AllowUndeclaredWarpDestinations && force.HasWonBattleThisTurn)))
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
            && !FindForce(stack.ForceId).IsEliminated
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
            .Where(force => force.IsActive && !force.IsEliminated)
            .Any(force =>
                GetDeparturesForForce(force.Id, respectTurnLimit: false).Count > 0
                || HasFutureHomeStarReinforcementMove(force));
    }

    private bool HasFutureHomeStarReinforcementMove(GameForceState force)
    {
        if (string.IsNullOrWhiteSpace(force.HomeStarId))
        {
            return false;
        }

        var homeStar = FindStar(force.HomeStarId);
        return IsHomeStarHeld(force, homeStar)
            && GetDestinationsForForce(homeStar.Id).Count > 0;
    }

    private bool IsHomeStarHeld(GameForceState force, GameStarState homeStar)
    {
        return string.IsNullOrWhiteSpace(homeStar.ControllerForceId)
            || AreAllied(FindForce(homeStar.ControllerForceId), force);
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

    private void UpdateVictoryConditions()
    {
        if (IsAllianceGame())
        {
            CheckAllianceVictory();
            return;
        }

        RefreshHomeStarLosses();
    }

    private bool IsAllianceGame()
    {
        return _state.Forces
            .Where(force => force.IsActive && !force.IsEliminated)
            .Select(force => force.TeamId)
            .Where(teamId => !string.IsNullOrWhiteSpace(teamId))
            .Distinct(StringComparer.Ordinal)
            .Skip(1)
            .Any();
    }

    private void CheckAllianceVictory()
    {
        var activeForces = _state.Forces
            .Where(force => force.IsActive && !force.IsEliminated)
            .ToList();
        var teams = activeForces
            .Select(force => force.TeamId)
            .Where(teamId => !string.IsNullOrWhiteSpace(teamId))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        foreach (var teamId in teams)
        {
            var enemyHomeStars = activeForces
                .Where(force => !string.Equals(force.TeamId, teamId, StringComparison.Ordinal))
                .Select(force => force.HomeStarId)
                .Where(starId => !string.IsNullOrWhiteSpace(starId))
                .Select(FindStar)
                .ToList();
            if (enemyHomeStars.Count == 0
                || enemyHomeStars.Any(star =>
                    string.IsNullOrWhiteSpace(star.ControllerForceId)
                    || !string.Equals(
                        FindForce(star.ControllerForceId).TeamId,
                        teamId,
                        StringComparison.Ordinal)))
            {
                continue;
            }

            SetWinner(teamId, teamId, $"The {teamId} alliance captures every enemy Home Star.");
            return;
        }
    }

    private void RefreshHomeStarLosses()
    {
        foreach (var force in _state.Forces.Where(force => force.IsActive && !force.IsEliminated))
        {
            if (string.IsNullOrWhiteSpace(force.HomeStarId))
            {
                continue;
            }

            var homeStar = FindStar(force.HomeStarId);
            var isLost = !string.IsNullOrWhiteSpace(homeStar.ControllerForceId)
                && !AreAllied(FindForce(homeStar.ControllerForceId), force);
            if (!isLost)
            {
                if (force.EliminationDueTurnNumber.HasValue)
                {
                    RecordEvent(
                        "home-star-regained",
                        $"{force.Name} regains {homeStar.Name} and avoids elimination.",
                        force.Id);
                    force.EliminationDueTurnNumber = null;
                    force.CapturedHomeStarByForceId = string.Empty;
                }

                continue;
            }

            if (force.EliminationDueTurnNumber.HasValue)
            {
                force.CapturedHomeStarByForceId = homeStar.ControllerForceId;
                continue;
            }

            var currentSeatNumber = _state.CurrentSeatNumber
                ?? throw new InvalidOperationException("Home Star capture occurred without an active seat.");
            var dueTurn = force.SeatNumber <= currentSeatNumber
                ? _state.TurnNumber + 1
                : _state.TurnNumber;
            force.EliminationDueTurnNumber = dueTurn;
            force.CapturedHomeStarByForceId = homeStar.ControllerForceId;
            RecordEvent(
                "home-star-lost",
                $"{force.Name} has until its next turn (Turn {dueTurn}) to regain {homeStar.Name}.",
                force.Id);
        }
    }

    private bool CheckEliminationForSeat(int seatNumber, int turnNumber)
    {
        if (IsAllianceGame())
        {
            return false;
        }

        var dueForces = _state.Forces
            .Where(force =>
                force.IsActive
                && !force.IsEliminated
                && force.SeatNumber == seatNumber
                && force.EliminationDueTurnNumber == turnNumber)
            .ToList();
        foreach (var force in dueForces)
        {
            var homeStar = FindStar(force.HomeStarId);
            if (string.IsNullOrWhiteSpace(homeStar.ControllerForceId)
                || AreAllied(FindForce(homeStar.ControllerForceId), force))
            {
                force.EliminationDueTurnNumber = null;
                force.CapturedHomeStarByForceId = string.Empty;
                continue;
            }

            if (EliminateForce(force))
            {
                return true;
            }
        }

        return false;
    }

    private bool EliminateForce(GameForceState force)
    {
        force.IsEliminated = true;
        force.EliminationDueTurnNumber = null;
        RecordEvent(
            "force-eliminated",
            $"{force.Name} is eliminated after failing to regain its Home Star.",
            force.Id);

        foreach (var star in _state.Stars)
        {
            var occupant = FindActiveOccupant(star);
            if (occupant != null)
            {
                ClaimSurrenderedShips(star, occupant.ForceId);
            }
        }

        if (_state.WarpJourneys.Any(journey => journey.OwnerForceId == force.Id))
        {
            _state.PendingEliminationForceId = force.Id;
            _state.PhaseId = "surrender-placement";
            RecordEvent(
                "surrender-placement-started",
                $"{force.Name} must place its in-flight fleets at stars of its choice before surrender.",
                force.Id);
            return true;
        }

        CompleteElimination();
        return _state.PhaseId != "movement";
    }

    private void CompleteElimination()
    {
        var survivors = _state.Forces
            .Where(candidate => candidate.IsActive && !candidate.IsEliminated)
            .ToList();
        if (survivors.Count == 1)
        {
            var winner = survivors[0];
            var winnerName = _state.Seats.Find(seat => seat.SeatNumber == winner.SeatNumber)?.PlayerName
                ?? winner.Name;
            SetWinner(winner.Id, winnerName, $"{winnerName} wins by remaining after all other players are eliminated.");
        }
    }

    private void SetWinner(string winnerId, string winnerName, string message)
    {
        if (_state.PhaseId == "completed")
        {
            return;
        }

        _state.WinnerId = winnerId;
        _state.WinnerName = winnerName;
        _state.ResultMessage = message;
        _state.PhaseId = "completed";
        RecordEvent("game-won", message);
    }

    private ShipStackState? FindActiveOccupant(GameStarState star)
    {
        return star.ShipStacks.Find(stack =>
            stack.ShipCount > 0 && !FindForce(stack.ForceId).IsEliminated);
    }

    private void ClaimSurrenderedShips(GameStarState star, string recipientForceId)
    {
        if (string.IsNullOrWhiteSpace(recipientForceId))
        {
            return;
        }

        var surrenderedStacks = star.ShipStacks
            .Where(stack => FindForce(stack.ForceId).IsEliminated)
            .ToList();
        foreach (var surrenderedStack in surrenderedStacks)
        {
            star.ShipStacks.Remove(surrenderedStack);
            AddShips(star, recipientForceId, surrenderedStack.ShipCount);
        }
    }

    private static void AddShips(GameStarState star, string forceId, int shipCount)
    {
        var stack = star.ShipStacks.Find(candidate => candidate.ForceId == forceId);
        if (stack == null)
        {
            star.ShipStacks.Add(new ShipStackState { ForceId = forceId, ShipCount = shipCount });
        }
        else
        {
            stack.ShipCount += shipCount;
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

    private WarpJourneyState FindUndeclaredJourneyForCurrentForce(string journeyId)
    {
        if (!IsRunning
            || !_state.AllowUndeclaredWarpDestinations
            || string.IsNullOrWhiteSpace(_state.CurrentForceId))
        {
            throw new GameActionException("There is no active undeclared warp journey.");
        }

        return _state.WarpJourneys.Find(journey =>
                journey.Id == journeyId
                && journey.OwnerForceId == _state.CurrentForceId
                && journey.IsDestinationUncommitted)
            ?? throw new GameActionException("That warp has no undeclared destination for the current force.");
    }

    private void AdvanceCurrentForceIfActionsComplete()
    {
        if (!IsRunning
            || _state.PhaseId != "movement"
            || string.IsNullOrWhiteSpace(_state.CurrentForceId))
        {
            return;
        }

        ResolvePendingUndeclaredArrivalsIfReady();
        if (!IsRunning
            || GetCombatBlockedArrivals().Count > 0
            || GetUndeclaredWarpJourneyDecisions().Count > 0)
        {
            return;
        }

        var force = FindForce(_state.CurrentForceId);
        if (force.HasDepartedThisTurn || GetAvailableDepartures().Count == 0)
        {
            AdvanceToNextDecision();
        }
    }

    private void ResolvePendingUndeclaredArrivalsIfReady()
    {
        if (!_state.AllowUndeclaredWarpDestinations
            || _state.PhaseId != "movement"
            || GetUndeclaredWarpJourneyDecisions().Count > 0)
        {
            return;
        }

        var arrivals = _state.WarpJourneys
            .Where(journey =>
                journey.OwnerForceId == _state.CurrentForceId
                && journey.IsArrivalPendingResolution)
            .GroupBy(journey => journey.DestinationStarId)
            .ToList();
        foreach (var group in arrivals)
        {
            var journeys = group.ToList();
            foreach (var journey in journeys)
            {
                journey.IsArrivalPendingResolution = false;
            }

            ResolveArrivals(group.Key, journeys);
            if (!IsRunning)
            {
                return;
            }
        }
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
