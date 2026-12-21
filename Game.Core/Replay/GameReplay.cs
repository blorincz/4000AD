using System.Text.Json;

namespace Game.Engine;

public sealed class GameReplayDocument
{
    public int SchemaVersion { get; init; } = 2;
    public DateTimeOffset CreatedUtc { get; init; } = DateTimeOffset.UtcNow;
    public string ScenarioId { get; init; } = string.Empty;
    public string VariantId { get; init; } = string.Empty;
    public string StopReason { get; set; } = string.Empty;
    public List<GameReplayFrame> Frames { get; init; } = [];
}

public sealed class GameReplayFrame
{
    public int FrameNumber { get; init; }
    public int TurnNumber { get; init; }
    public string Action { get; init; } = string.Empty;
    public List<GameEventState> Events { get; init; } = [];
    public GameState State { get; init; } = new();
}

public sealed class GameReplayRecorder
{
    private readonly GameReplayDocument _document;
    private int _lastEventCount;

    public GameReplayRecorder(GameState initialState)
    {
        _document = new GameReplayDocument
        {
            ScenarioId = initialState.ScenarioId,
            VariantId = initialState.VariantId
        };
        Capture(initialState, "Initial game state");
    }

    public void Capture(GameState state, string action)
    {
        var newEvents = state.Events
            .Skip(_lastEventCount)
            .Select(gameEvent => new GameEventState
            {
                Sequence = gameEvent.Sequence,
                TurnNumber = gameEvent.TurnNumber,
                SeatNumber = gameEvent.SeatNumber,
                ForceId = gameEvent.ForceId,
                Type = gameEvent.Type,
                Message = gameEvent.Message
            })
            .ToList();
        _lastEventCount = state.Events.Count;
        _document.Frames.Add(new GameReplayFrame
        {
            FrameNumber = _document.Frames.Count,
            TurnNumber = state.TurnNumber,
            Action = action,
            Events = newEvents,
            State = CloneStateWithoutEvents(state)
        });
    }

    public void SetStopReason(string stopReason)
    {
        _document.StopReason = stopReason;
    }

    public string Save(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new IOException($"Could not determine a directory for replay path '{path}'.");
        Directory.CreateDirectory(directory);
        File.WriteAllText(fullPath, JsonSerializer.Serialize(_document, ReplayJson.Options));
        return fullPath;
    }

    private static GameState CloneStateWithoutEvents(GameState state)
    {
        var stateWithoutEvents = new GameState
        {
            ScenarioId = state.ScenarioId,
            ScenarioName = state.ScenarioName,
            VariantId = state.VariantId,
            VariantName = state.VariantName,
            PlayerCount = state.PlayerCount,
            AllowUndeclaredWarpDestinations = state.AllowUndeclaredWarpDestinations,
            UseDiceBattleResolution = state.UseDiceBattleResolution,
            RerollTiedBattleDice = state.RerollTiedBattleDice,
            UseBattleDiceModifiers = state.UseBattleDiceModifiers,
            TurnNumber = state.TurnNumber,
            PhaseId = state.PhaseId,
            CurrentSeatNumber = state.CurrentSeatNumber,
            CurrentForceIndex = state.CurrentForceIndex,
            CurrentForceId = state.CurrentForceId,
            NextWarpJourneyNumber = state.NextWarpJourneyNumber,
            NextBattleNumber = state.NextBattleNumber,
            PendingEliminationForceId = state.PendingEliminationForceId,
            WinnerId = state.WinnerId,
            WinnerName = state.WinnerName,
            ResultMessage = state.ResultMessage,
            Seats = state.Seats,
            Forces = state.Forces,
            Stars = state.Stars,
            WarpJourneys = state.WarpJourneys,
            PendingBattles = state.PendingBattles,
            RulePolicies = state.RulePolicies
        };
        var json = JsonSerializer.Serialize(stateWithoutEvents, ReplayJson.Options);
        return JsonSerializer.Deserialize<GameState>(json, ReplayJson.Options)
            ?? throw new InvalidDataException("Could not copy the game state for the replay.");
    }
}

public sealed class GameReplayPlayer
{
    private GameReplayPlayer(GameReplayDocument document)
    {
        Document = document;
    }

    public GameReplayDocument Document { get; }
    public int CurrentFrameIndex { get; private set; }
    public GameReplayFrame CurrentFrame => Document.Frames[CurrentFrameIndex];

    public static GameReplayPlayer Load(string path)
    {
        var json = File.ReadAllText(path);
        var document = JsonSerializer.Deserialize<GameReplayDocument>(json, ReplayJson.Options)
            ?? throw new InvalidDataException($"Replay '{path}' is empty or invalid.");
        if (document.SchemaVersion is not 1 and not 2)
        {
            throw new InvalidDataException(
                $"Replay schema version {document.SchemaVersion} is not supported.");
        }

        if (document.Frames.Count == 0
            || document.Frames.Where((frame, index) => frame.FrameNumber != index).Any())
        {
            throw new InvalidDataException("Replay frames are missing or out of sequence.");
        }

        return new GameReplayPlayer(document);
    }

    public bool MoveNext()
    {
        if (CurrentFrameIndex + 1 >= Document.Frames.Count)
        {
            return false;
        }

        CurrentFrameIndex++;
        return true;
    }

    public bool MovePrevious()
    {
        if (CurrentFrameIndex == 0)
        {
            return false;
        }

        CurrentFrameIndex--;
        return true;
    }
}

internal static class ReplayJson
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };
}
