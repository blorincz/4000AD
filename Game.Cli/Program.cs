using Game.Engine;
using Game.Scenarios;

return GameCli.Run(args);

internal static class GameCli
{
    private const string DefaultScenarioPath = "Data\\Scenarios\\Classic4000AD\\scenario.json";

    public static int Run(string[] args)
    {
        CliOptions options;
        try
        {
            options = ParseOptions(args);
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine(exception.Message);
            PrintUsage();
            return 2;
        }

        if (options.ShowHelp)
        {
            PrintUsage();
            return 0;
        }

        if (string.IsNullOrWhiteSpace(options.VariantId) || options.PlayerCount is null)
        {
            Console.Error.WriteLine("Specify both --variant and --players.");
            PrintUsage();
            return 2;
        }

        try
        {
            var scenario = new ScenarioLoader().Load(options.ScenarioPath ?? DefaultScenarioPath);
            var state = new GameSetupService().CreateNewGame(scenario, options.VariantId, options.PlayerCount.Value);
            var session = new GameSession(scenario, state);
            session.Start();
            PrintState(state);
            return options.Interactive ? RunInteractive(session) : 0;
        }
        catch (GameSetupException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 2;
        }
        catch (IOException exception)
        {
            Console.Error.WriteLine($"Could not load scenario: {exception.Message}");
            return 1;
        }
        catch (UnauthorizedAccessException exception)
        {
            Console.Error.WriteLine($"Could not load scenario: {exception.Message}");
            return 1;
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine($"Invalid game setup arguments: {exception.Message}");
            return 2;
        }
    }

    private static CliOptions ParseOptions(string[] args)
    {
        var options = new CliOptions();
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--help":
                case "-h":
                    options.ShowHelp = true;
                    break;
                case "--interactive":
                    options.Interactive = true;
                    break;
                case "--scenario":
                    options.ScenarioPath = ReadValue(args, ref index, "--scenario");
                    break;
                case "--variant":
                    options.VariantId = ReadValue(args, ref index, "--variant");
                    break;
                case "--players":
                    var playerCount = ReadValue(args, ref index, "--players");
                    if (!int.TryParse(playerCount, out var parsedPlayerCount))
                    {
                        throw new ArgumentException($"'{playerCount}' is not a valid player count.");
                    }

                    options.PlayerCount = parsedPlayerCount;
                    break;
                default:
                    throw new ArgumentException($"Unknown option '{args[index]}'.");
            }
        }

        return options;
    }

    private static string ReadValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Option '{option}' requires a value.");
        }

        return args[++index];
    }

    private static int RunInteractive(GameSession session)
    {
        Console.WriteLine("Travel and arrival are processed automatically during each force's movement step.");
        while (session.IsRunning)
        {
            var state = session.State;
            Console.WriteLine();
            Console.WriteLine(session.CurrentTurnLabel);
            var departures = session.GetAvailableDepartures();
            var actions = new List<string>();
            if (departures.Count > 0)
            {
                actions.Add("Depart");
            }

            actions.Add("Inspect state");
            actions.Add($"Finish {state.CurrentForceId}'s movement");
            actions.Add("Quit");
            for (var index = 0; index < actions.Count; index++)
            {
                Console.WriteLine($"{index + 1}. {actions[index]}");
            }

            var actionChoice = ReadNumberedChoice("Action", actions.Count);
            if (actionChoice is null || actionChoice == 0 || actions[actionChoice.Value - 1] == "Quit")
            {
                return 0;
            }

            var selectedAction = actions[actionChoice.Value - 1];
            if (selectedAction == "Inspect state")
            {
                PrintState(state);
            }
            else if (selectedAction == "Depart")
            {
                var previousEventCount = state.Events.Count;
                if (!RunDeparture(session, departures))
                {
                    continue;
                }

                PrintEventsSince(state, previousEventCount);
                PrintState(state);
            }
            else
            {
                var previousEventCount = state.Events.Count;
                session.FinishCurrentForceTurn();
                PrintEventsSince(state, previousEventCount);
                PrintState(state);
            }
        }

        if (session.State.PhaseId == "stalled")
        {
            Console.WriteLine("Movement is stalled until another game rule or action is implemented.");
            PrintState(session.State);
        }

        return 0;
    }

    private static bool RunDeparture(GameSession session, IReadOnlyList<DepartureOption> departures)
    {
        Console.WriteLine("Choose an origin star and force:");
        for (var index = 0; index < departures.Count; index++)
        {
            var departure = departures[index];
            var force = session.State.Forces.Find(candidate => candidate.Id == departure.ForceId)!;
            Console.WriteLine(
                $"{index + 1}. {departure.OriginStarName} — {force.Name}, " +
                $"{departure.ShipsAvailable} ships, warp {departure.WarpNumber}");
        }

        var originChoice = ReadNumberedChoice("Origin", departures.Count);
        if (originChoice is null || originChoice == 0)
        {
            return false;
        }

        var selectedDeparture = departures[originChoice.Value - 1];
        var destinations = session.GetValidDestinations(selectedDeparture.OriginStarId);
        if (destinations.Count == 0)
        {
            Console.WriteLine("No valid destinations are available.");
            return false;
        }

        Console.WriteLine("Choose a destination (opposing-team occupied stars are excluded):");
        for (var index = 0; index < destinations.Count; index++)
        {
            var destination = destinations[index];
            Console.WriteLine(
                $"{index + 1}. {destination.StarName} — {destination.TravelTimeTurns} turn(s)");
        }

        var destinationChoice = ReadNumberedChoice("Destination", destinations.Count);
        if (destinationChoice is null || destinationChoice == 0)
        {
            return false;
        }

        var shipCount = ReadShipCount(selectedDeparture.ShipsAvailable);
        if (shipCount is null)
        {
            return false;
        }

        try
        {
            session.Depart(
                selectedDeparture,
                destinations[destinationChoice.Value - 1].StarId,
                shipCount.Value);
            return true;
        }
        catch (GameActionException exception)
        {
            Console.WriteLine(exception.Message);
            return false;
        }
    }

    private static int? ReadNumberedChoice(string prompt, int choiceCount)
    {
        while (true)
        {
            Console.Write($"{prompt} (1-{choiceCount}, 0 to cancel): ");
            var input = Console.ReadLine();
            if (input == null)
            {
                return null;
            }

            if (int.TryParse(input, out var choice) && choice >= 0 && choice <= choiceCount)
            {
                return choice;
            }

            Console.WriteLine($"Enter a number from 0 to {choiceCount}.");
        }
    }

    private static int? ReadShipCount(int maximum)
    {
        while (true)
        {
            Console.Write($"Ships to send (1-{maximum}, 0 to cancel): ");
            var input = Console.ReadLine();
            if (input == null)
            {
                return null;
            }

            if (input == "0")
            {
                return null;
            }

            if (int.TryParse(input, out var shipCount) && shipCount >= 1 && shipCount <= maximum)
            {
                return shipCount;
            }

            Console.WriteLine($"Enter a ship count from 1 to {maximum}.");
        }
    }

    private static void PrintEventsSince(GameState state, int previousEventCount)
    {
        foreach (var gameEvent in state.Events.Skip(previousEventCount))
        {
            Console.WriteLine($"[{gameEvent.Type}] {gameEvent.Message}");
        }
    }

    private static void PrintState(GameState state)
    {
        Console.WriteLine(GameStateInspector.ToJson(state));
    }

    private static void PrintUsage()
    {
        Console.WriteLine(
            "Usage: dotnet run --project Game.Cli\\Game.Cli.csproj -- " +
            "--variant <variant-id> --players <count> " +
            "[--scenario <path>] [--interactive]");
    }

    private sealed class CliOptions
    {
        public string? ScenarioPath { get; set; }
        public string? VariantId { get; set; }
        public int? PlayerCount { get; set; }
        public bool Interactive { get; set; }
        public bool ShowHelp { get; set; }
    }
}
