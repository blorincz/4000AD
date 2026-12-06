# 4000AD

A 2D project built with Godot 4.7.2 .NET.

Open `project.godot` with the Godot .NET editor to run the project.

## Headless game play

The standalone .NET CLI creates a game state from a scenario and variant, then prints a JSON snapshot:

```powershell
dotnet run --project Game.Cli\Game.Cli.csproj -- --variant variant-3 --players 2 --interactive
```

The numbered prompt supports Depart, inspect state, and finish the current force's movement. Depart choices
list numbered origin stars and destinations with calculated travel times. Existing warps travel and arrive
automatically at the start of their force's movement step. Arriving fleets automatically resolve classic
ship-count combat. Alliance games end when one team controls every enemy Home Star. In Independents, a
captured Home Star must be regained on the player's next turn or that player is eliminated; in-flight fleets
must then choose a surrender destination. Each action prints a summary of the player's last move and force positions.

Run an AI-vs-AI game and save a JSON snapshot replay after each action:

```powershell
dotnet run --project Game.Cli\Game.Cli.csproj -- --variant variant-3 --players 2 --ai-vs-ai
```

By default, seats use Aggressive, Defensive, Expansionist, and Balanced strategies in that order,
repeating the sequence if needed. Set a specific strategy per seat and a turn limit with
`--strategies aggressive,defensive --max-turns 100`; save to a chosen path with
`--replay-file Replays\test-game.json`. Replay files
can be stepped forward or backward with:

```powershell
dotnet run --project Game.Cli\Game.Cli.csproj -- --replay Replays\test-game.json
```

Run the core engine tests with:

```powershell
dotnet test Game.Core.Tests\Game.Core.Tests.csproj
```
