using System.Text.Json;

namespace Game.Engine;

public static class GameStateInspector
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static string ToJson(GameState state)
    {
        return JsonSerializer.Serialize(state, JsonOptions);
    }
}
