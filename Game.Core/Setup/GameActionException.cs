namespace Game.Engine;

public sealed class GameActionException : InvalidOperationException
{
    public GameActionException(string message)
        : base(message)
    {
    }
}
