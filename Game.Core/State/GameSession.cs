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

        return GetDestinationsForForce(_state.CurrentForceId, originStarId);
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
            TryArrive(journey);
        }

        AdvanceToNextDecision();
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
                if (GetAvailableDepartures().Count > 0)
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
        AdvanceWarpJourneys(force.Id);
    }

    private void AdvanceWarpJourneys(string forceId)
    {
        var journeys = _state.WarpJourneys
            .Where(journey => journey.OwnerForceId == forceId)
            .OrderByDescending(journey => journey.HyperspaceLevel)
            .ThenBy(journey => journey.WarpNumber)
            .ToList();

        foreach (var journey in journeys)
        {
            if (journey.IsArrivalBlockedByCombat)
            {
                if (HasOpposingShips(FindStar(journey.DestinationStarId), FindForce(forceId)))
                {
                    RecordEvent(
                        "arrival-waiting",
                        $"{journey.Id} is waiting at hyperspace level {journey.HyperspaceLevel}; " +
                        "opposing ships now occupy its destination.",
                        forceId);
                    continue;
                }

                TryArrive(journey);
                continue;
            }

            journey.HyperspaceLevel++;
            if (journey.HyperspaceLevel > MaximumHyperspaceLevel)
            {
                _state.WarpJourneys.Remove(journey);
                RecordEvent(
                    "journey-lost",
                    $"{journey.Id} passed hyperspace level {MaximumHyperspaceLevel}; its ships are lost.",
                    forceId);
                continue;
            }

            RecordEvent(
                "travel",
                $"{journey.Id} advances to hyperspace level {journey.HyperspaceLevel} of {journey.TravelTimeTurns}.",
                forceId);
            if (journey.HyperspaceLevel >= journey.TravelTimeTurns)
            {
                TryArrive(journey);
            }
        }
    }

    private void TryArrive(WarpJourneyState journey)
    {
        var destination = FindStar(journey.DestinationStarId);
        var ownerForce = FindForce(journey.OwnerForceId);
        if (HasOpposingShips(destination, ownerForce))
        {
            journey.IsArrivalBlockedByCombat = true;
            RecordEvent(
                "arrival-blocked",
                $"{journey.Id} cannot arrive at {destination.Name} because opposing ships occupy it; " +
                "combat is not implemented.",
                ownerForce.Id);
            return;
        }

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

        if (destination.ShipStacks.Count == journey.ShipStacks.Count
            || string.IsNullOrWhiteSpace(destination.ControllerForceId)
            || !AreAllied(FindForce(destination.ControllerForceId), ownerForce))
        {
            destination.ControllerForceId = journey.ShipStacks[0].ForceId;
        }

        _state.WarpJourneys.Remove(journey);
        RecordEvent(
            "arrived",
            $"{journey.Id} arrives at {destination.Name} with " +
            $"{journey.ShipStacks.Sum(stack => stack.ShipCount)} ships.",
            ownerForce.Id);
    }

    private IReadOnlyList<DepartureOption> GetDeparturesForForce(string forceId, bool respectTurnLimit)
    {
        var force = FindForce(forceId);
        if (!force.IsActive
            || (respectTurnLimit && force.HasDepartedThisTurn)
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
            if (stack == null || GetDestinationsForForce(forceId, star.Id).Count == 0)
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

    private IReadOnlyList<DestinationOption> GetDestinationsForForce(string forceId, string originStarId)
    {
        var origin = _scenario.Galaxy.Stars.Find(star => star.Id == originStarId);
        if (origin == null)
        {
            return [];
        }

        var force = FindForce(forceId);
        return _scenario.Galaxy.Stars
            .Where(star => star.Id != originStarId)
            .Select(star => new
            {
                Star = star,
                Turns = TravelDistanceCalculator.Calculate(_scenario.Galaxy, origin, star)
            })
            .Where(candidate =>
                candidate.Turns is > 0 and <= MaximumHyperspaceLevel
                && !HasOpposingShips(FindStar(candidate.Star.Id), force))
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
        if (_state.WarpJourneys.Any(journey => !journey.IsArrivalBlockedByCombat))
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
