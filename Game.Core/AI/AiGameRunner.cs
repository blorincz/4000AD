namespace Game.Engine;

public sealed record AiGameRunResult(int ActionsTaken, string StopReason);

public sealed class AiGameRunner
{
    private const int MaximumActions = 50_000;
    private readonly AiPlayerController _controller = new();

    public AiGameRunResult Run(
        GameSession session,
        GameReplayRecorder replay,
        int maximumTurnNumber,
        Action<string>? onAction = null)
    {
        if (maximumTurnNumber < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumTurnNumber));
        }

        var actionsTaken = 0;
        var stopReason = string.Empty;
        while (session.IsRunning)
        {
            if (session.State.TurnNumber > maximumTurnNumber)
            {
                stopReason = "Turn limit reached.";
                break;
            }

            if (actionsTaken >= MaximumActions)
            {
                stopReason = "Safety action limit reached.";
                break;
            }

            var seatNumber = session.State.CurrentSeatNumber
                ?? throw new GameActionException("The running game has no active seat.");
            var seat = session.State.Seats.Find(candidate => candidate.SeatNumber == seatNumber)
                ?? throw new GameActionException($"Unknown seat {seatNumber}.");
            if (!seat.IsAi)
            {
                stopReason = $"Stopped at human-controlled seat {seatNumber}.";
                break;
            }

            var turnNumber = session.State.TurnNumber;
            var move = _controller.PlayOneAction(session);
            actionsTaken++;
            var actionDescription =
                $"Turn {turnNumber}, Seat {seatNumber} ({seat.PlayerName}, {move.StrategyId}): {move.Description}.";
            replay.Capture(session.State, actionDescription);
            onAction?.Invoke(actionDescription);
        }

        if (string.IsNullOrEmpty(stopReason))
        {
            stopReason = session.State.PhaseId switch
            {
                "completed" => session.State.ResultMessage,
                "stalled" => "Game stalled: no legal departures or advancing warp journeys remain.",
                _ => $"Game stopped in phase '{session.State.PhaseId}'."
            };
        }

        replay.SetStopReason(stopReason);
        return new AiGameRunResult(actionsTaken, stopReason);
    }
}
