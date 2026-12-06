using System.Text.Json;

namespace Game.Engine;

public sealed class GameReplayDocument
{
    public int SchemaVersion { get; init; } = 1;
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
    public GameState State { get; init; } = new();
}

public sealed class GameReplayRecorder
{
    private readonly GameReplayDocument _document;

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
        _document.Frames.Add(new GameReplayFrame
        {
            FrameNumber = _document.Frames.Count,
            TurnNumber = state.TurnNumber,
            Action = action,
            State = CloneState(state)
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

    internal static GameState CloneState(GameState state)
    {
        var json = JsonSerializer.Serialize(state, ReplayJson.Options);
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
        if (document.SchemaVersion != 1)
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
