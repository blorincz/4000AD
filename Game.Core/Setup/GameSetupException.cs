namespace Game.Engine;

public sealed class GameSetupException : Exception
{
    public GameSetupException(IEnumerable<string> errors)
        : base($"Game setup failed:{Environment.NewLine}- {string.Join($"{Environment.NewLine}- ", errors)}")
    {
        Errors = errors.ToArray();
    }

    public IReadOnlyList<string> Errors { get; }
}
