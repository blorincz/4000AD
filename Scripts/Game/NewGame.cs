using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Engine;
using Game.Scenarios;
using Game.ScenarioEditor;
using Godot;

public sealed record GameSeatLaunchConfiguration(bool IsAi, string StrategyId);

public partial class NewGame : Control
{
    private const string ScenarioResourcePath = "res://Data/Scenarios/Classic4000AD/scenario.json";
    private const int AiTurnLimitIncrement = 100;
    public static string LaunchVariantId { get; set; } = "variant-3";
    public static int LaunchPlayerCount { get; set; } = 2;
    public static bool LaunchUndeclaredWarpDestinations { get; set; } = true;
    public static bool LaunchDiceBattleResolution { get; set; }
    public static bool LaunchRerollTiedBattleDice { get; set; }
    public static bool LaunchBattleDiceModifiers { get; set; }
    public static IReadOnlyList<GameSeatLaunchConfiguration> LaunchSeatConfigurations { get; set; } =
    [
        new(false, AiStrategyIds.Random),
        new(false, AiStrategyIds.Random)
    ];

    private VBoxContainer _layout;
    private Label _gameTitle;
    private Label _status;
    private Label _playerStatusSummary;
    private Label _actionPrompt;
    private SpinBox _shipCount;
    private Button _makeJourneyButton;
    private Button _endMoveButton;
    private Button _saveReplayButton;
    private Button _continueAiButton;
    private VBoxContainer _specialActionBar;
    private HBoxContainer _combatActionRow;
    private VBoxContainer _diceBattleActionRow;
    private HBoxContainer _warpActionRow;
    private HBoxContainer _surrenderActionRow;
    private Label _diceBattleSummaryLabel;
    private OptionButton _retreatDestinationSelector;
    private Button _continueBattleButton;
    private Button _retreatBattleButton;
    private OptionButton _blockedArrivalSelector;
    private OptionButton _redirectDestinationSelector;
    private Button _redirectButton;
    private OptionButton _undeclaredJourneySelector;
    private OptionButton _undeclaredDestinationSelector;
    private Button _emergeWarpButton;
    private Button _continueWarpButton;
    private OptionButton _surrenderJourneySelector;
    private OptionButton _surrenderDestinationSelector;
    private Button _placeSurrenderedFleetButton;
    private GalaxyCanvas _board;
    private GameSession _session;
    private GameReplayRecorder _replayRecorder;
    private DepartureOption _selectedDeparture;
    private DestinationOption _selectedDestination;
    private bool _replaySaved;
    private bool _aiTurnScheduled;
    private bool _aiPaused;
    private int _aiTurnLimit = AiTurnLimitIncrement;
    private string _lastSavedReplayPath = string.Empty;
    private readonly List<string> _blockedJourneyIds = [];
    private readonly List<string> _redirectDestinationIds = [];
    private readonly List<string> _undeclaredJourneyIds = [];
    private readonly List<string> _undeclaredDestinationIds = [];
    private readonly List<string> _surrenderJourneyIds = [];
    private readonly List<string> _surrenderDestinationIds = [];
    private readonly List<string> _retreatDestinationIds = [];

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildLayout();

        try
        {
            LoadDefaultGame();
        }
        catch (Exception exception) when (
            exception is IOException or ArgumentException or GameSetupException)
        {
            _status.Text = exception.Message;
            GD.PushError($"Could not create the default game: {exception}");
        }
    }

    private void BuildLayout()
    {
        _layout = new VBoxContainer();
        _layout.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _layout.AddThemeConstantOverride("separation", 0);
        AddChild(_layout);

        var header = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 48)
        };
        header.AddThemeConstantOverride("separation", 16);
        _layout.AddChild(header);

        _gameTitle = new Label
        {
            Text = "4000 A.D.",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _gameTitle.AddThemeFontSizeOverride("font_size", 20);
        header.AddChild(_gameTitle);

        _status = new Label
        {
            Text = "Turn 0 | Setup",
            VerticalAlignment = VerticalAlignment.Center
        };
        header.AddChild(_status);

        var mainMenuButton = new Button
        {
            Text = "Main Menu",
            CustomMinimumSize = new Vector2(120, 40)
        };
        mainMenuButton.Pressed += OpenMainMenu;
        header.AddChild(mainMenuButton);

        _saveReplayButton = new Button
        {
            Text = "Save Replay",
            CustomMinimumSize = new Vector2(120, 40)
        };
        _saveReplayButton.Pressed += SaveReplay;
        header.AddChild(_saveReplayButton);

        _continueAiButton = new Button
        {
            Text = $"Continue AI ({AiTurnLimitIncrement} turns)",
            CustomMinimumSize = new Vector2(190, 40),
            Visible = false
        };
        _continueAiButton.Pressed += ContinueAiGame;
        header.AddChild(_continueAiButton);

        var playerStatusRow = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 40)
        };
        _layout.AddChild(playerStatusRow);
        _playerStatusSummary = new Label
        {
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        playerStatusRow.AddChild(_playerStatusSummary);

        var actionBar = new HBoxContainer
        {
            CustomMinimumSize = new Vector2(0, 64)
        };
        actionBar.AddThemeConstantOverride("separation", 8);
        _layout.AddChild(actionBar);

        _actionPrompt = new Label
        {
            Text = "Select an origin star, then a destination.",
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        actionBar.AddChild(_actionPrompt);

        actionBar.AddChild(new Label
        {
            Text = "Ships",
            VerticalAlignment = VerticalAlignment.Center
        });

        _shipCount = new SpinBox
        {
            MinValue = 0,
            MaxValue = 1,
            Value = 0,
            Step = 1,
            Rounded = true,
            Editable = false,
            CustomMinimumSize = new Vector2(80, 40)
        };
        _shipCount.ValueChanged += _ => RefreshInteractionState();
        actionBar.AddChild(_shipCount);

        _makeJourneyButton = new Button
        {
            Text = "Make Journey",
            Disabled = true,
            CustomMinimumSize = new Vector2(140, 40)
        };
        _makeJourneyButton.Pressed += MakeJourney;
        actionBar.AddChild(_makeJourneyButton);

        _endMoveButton = new Button
        {
            Text = "End Move",
            Disabled = true,
            CustomMinimumSize = new Vector2(120, 40)
        };
        _endMoveButton.Pressed += EndMove;
        actionBar.AddChild(_endMoveButton);

        _specialActionBar = new VBoxContainer
        {
            Visible = false
        };
        _specialActionBar.AddThemeConstantOverride("separation", 4);
        _layout.AddChild(_specialActionBar);

        _combatActionRow = new HBoxContainer();
        _combatActionRow.AddThemeConstantOverride("separation", 8);
        _specialActionBar.AddChild(_combatActionRow);
        _combatActionRow.AddChild(new Label
        {
            Text = "Tied arrival",
            VerticalAlignment = VerticalAlignment.Center
        });
        _blockedArrivalSelector = new OptionButton { CustomMinimumSize = new Vector2(180, 40) };
        _blockedArrivalSelector.ItemSelected += index => PopulateRedirectDestinations((int)index);
        _combatActionRow.AddChild(_blockedArrivalSelector);
        _redirectDestinationSelector = new OptionButton { CustomMinimumSize = new Vector2(180, 40) };
        _combatActionRow.AddChild(_redirectDestinationSelector);
        _redirectButton = new Button
        {
            Text = "Redirect",
            CustomMinimumSize = new Vector2(110, 40)
        };
        _redirectButton.Pressed += RedirectTiedArrival;
        _combatActionRow.AddChild(_redirectButton);

        _diceBattleActionRow = new VBoxContainer { Visible = false };
        _diceBattleActionRow.AddThemeConstantOverride("separation", 4);
        _specialActionBar.AddChild(_diceBattleActionRow);
        _diceBattleSummaryLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        _diceBattleActionRow.AddChild(_diceBattleSummaryLabel);
        var diceBattleControls = new HBoxContainer();
        diceBattleControls.AddThemeConstantOverride("separation", 8);
        _diceBattleActionRow.AddChild(diceBattleControls);
        _continueBattleButton = new Button
        {
            Text = "Continue Battle",
            CustomMinimumSize = new Vector2(150, 40)
        };
        _continueBattleButton.Pressed += ContinueDiceBattle;
        diceBattleControls.AddChild(_continueBattleButton);
        _retreatDestinationSelector = new OptionButton
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(200, 40)
        };
        diceBattleControls.AddChild(_retreatDestinationSelector);
        _retreatBattleButton = new Button
        {
            Text = "Retreat",
            CustomMinimumSize = new Vector2(110, 40)
        };
        _retreatBattleButton.Pressed += RetreatFromDiceBattle;
        diceBattleControls.AddChild(_retreatBattleButton);

        _warpActionRow = new HBoxContainer { Visible = false };
        _warpActionRow.AddThemeConstantOverride("separation", 8);
        _specialActionBar.AddChild(_warpActionRow);
        _warpActionRow.AddChild(new Label
        {
            Text = "Undeclared warp",
            VerticalAlignment = VerticalAlignment.Center
        });
        _undeclaredJourneySelector = new OptionButton { CustomMinimumSize = new Vector2(220, 40) };
        _undeclaredJourneySelector.ItemSelected += index =>
        {
            PopulateUndeclaredDestinations((int)index);
            RefreshUndeclaredWarpHighlights();
        };
        _warpActionRow.AddChild(_undeclaredJourneySelector);
        _undeclaredDestinationSelector = new OptionButton
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(220, 40)
        };
        _warpActionRow.AddChild(_undeclaredDestinationSelector);
        _emergeWarpButton = new Button
        {
            Text = "Arrive",
            CustomMinimumSize = new Vector2(100, 40)
        };
        _emergeWarpButton.Pressed += ArriveUndeclaredWarpJourney;
        _warpActionRow.AddChild(_emergeWarpButton);
        _continueWarpButton = new Button
        {
            Text = "Continue",
            CustomMinimumSize = new Vector2(110, 40)
        };
        _continueWarpButton.Pressed += ContinueUndeclaredWarpJourney;
        _warpActionRow.AddChild(_continueWarpButton);

        _surrenderActionRow = new HBoxContainer();
        _surrenderActionRow.AddThemeConstantOverride("separation", 8);
        _specialActionBar.AddChild(_surrenderActionRow);
        _surrenderActionRow.AddChild(new Label
        {
            Text = "Surrender fleet",
            VerticalAlignment = VerticalAlignment.Center
        });
        _surrenderJourneySelector = new OptionButton { CustomMinimumSize = new Vector2(150, 40) };
        _surrenderJourneySelector.ItemSelected += index => PopulateSurrenderDestinations((int)index);
        _surrenderActionRow.AddChild(_surrenderJourneySelector);
        _surrenderDestinationSelector = new OptionButton { CustomMinimumSize = new Vector2(150, 40) };
        _surrenderActionRow.AddChild(_surrenderDestinationSelector);
        _placeSurrenderedFleetButton = new Button
        {
            Text = "Place",
            CustomMinimumSize = new Vector2(90, 40)
        };
        _placeSurrenderedFleetButton.Pressed += PlaceSurrenderedFleet;
        _surrenderActionRow.AddChild(_placeSurrenderedFleetButton);
    }

    private void LoadDefaultGame()
    {
        var scenarioData = new ScenarioLoader().Load(
            ProjectSettings.GlobalizePath(ScenarioResourcePath));
        var initialState = new GameSetupService().CreateNewGame(
            scenarioData,
            LaunchVariantId,
            LaunchPlayerCount,
            LaunchUndeclaredWarpDestinations,
            LaunchDiceBattleResolution,
            LaunchRerollTiedBattleDice,
            LaunchBattleDiceModifiers);
        if (LaunchSeatConfigurations.Count != initialState.Seats.Count)
        {
            throw new InvalidOperationException(
                "The selected game does not have a control setting for every player.");
        }

        for (var index = 0; index < initialState.Seats.Count; index++)
        {
            var seat = initialState.Seats[index];
            var configuration = LaunchSeatConfigurations[index];
            seat.IsAi = configuration.IsAi;
            seat.StrategyId = configuration.IsAi
                ? configuration.StrategyId
                : string.Empty;
        }

        var boardImagePath = $"res://Data/Scenarios/Classic4000AD/{scenarioData.Theme.BoardImage}";
        var backgroundTexture = ResourceLoader.Load<Texture2D>(boardImagePath);
        if (backgroundTexture == null)
        {
            throw new InvalidDataException($"Could not load the scenario board image '{boardImagePath}'.");
        }

        _session = new GameSession(scenarioData, initialState);
        _session.Start();
        _makeJourneyButton.Text = initialState.AllowUndeclaredWarpDestinations
            ? "Enter Hyperspace"
            : "Make Journey";
        _actionPrompt.Text = initialState.AllowUndeclaredWarpDestinations
            ? "Select an origin and ship count, then enter hyperspace."
            : "Select an origin, then a destination.";
        _gameTitle.Text =
            $"{scenarioData.Scenario.Name} | {_session.State.VariantName} | {_session.State.PlayerCount} players";
        _replayRecorder = new GameReplayRecorder(_session.State);
        SaveReplayIfFinished();

        _board = new GalaxyCanvas
        {
            Galaxy = scenarioData.Galaxy,
            DisplayState = _session.State,
            BackgroundTexture = backgroundTexture,
            ShowHyperspaceTracks = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _board.StarSelected += OnStarSelected;
        _board.SectorSelected += OnSectorSelected;
        _layout.AddChild(_board);

        RefreshInteractionState();
        ScheduleConfiguredAiTurn();
    }

    private void OnStarSelected(string starId)
    {
        if (_session == null
            || !_session.IsRunning
            || _session.State.PhaseId != "movement"
            || IsCurrentSeatAi())
        {
            return;
        }

        var destinations = _selectedDeparture == null
            || _session.State.AllowUndeclaredWarpDestinations
            ? []
            : _session.GetValidDestinations(_selectedDeparture.OriginStarId);
        var selectedDestination = destinations.FirstOrDefault(destination => destination.StarId == starId);
        if (selectedDestination != null)
        {
            _selectedDestination = selectedDestination;
            _board.SelectedGameDestinationStarId = starId;
            _board.QueueRedraw();
            RefreshInteractionState(
                $"Destination {selectedDestination.StarName} selected " +
                $"({selectedDestination.TravelTimeTurns} turn{(selectedDestination.TravelTimeTurns == 1 ? "" : "s")}).");
            return;
        }

        var departure = _session.GetAvailableDepartures()
            .FirstOrDefault(candidate => candidate.OriginStarId == starId);
        if (departure != null)
        {
            _selectedDeparture = departure;
            _selectedDestination = null;
            _shipCount.MaxValue = departure.ShipsAvailable;
            _shipCount.Value = 0;
            _board.SelectedGameOriginStarId = starId;
            _board.SelectedGameDestinationStarId = string.Empty;
            _board.QueueRedraw();
            RefreshInteractionState(
                $"Origin {departure.OriginStarName} selected. Choose a destination and ship count in either order.");
            return;
        }

        RefreshInteractionState(
            _selectedDeparture == null
                ? "That star has no available departure for the current force."
                : "That star is not a valid destination. Choose an available origin or a valid destination.");
    }

    private void OnSectorSelected(int row, int column)
    {
        _board.SelectedRow = row;
        _board.SelectedColumn = column;
        _board.QueueRedraw();
    }

    private void MakeJourney()
    {
        if (_selectedDeparture == null || _shipCount.Value < 1)
        {
            return;
        }

        var useUndeclaredDestinationRule = _session.State.AllowUndeclaredWarpDestinations;
        if (!useUndeclaredDestinationRule && _selectedDestination == null)
        {
            return;
        }

        try
        {
            var previousEventCount = _session.State.Events.Count;
            var shipCount = (int)Math.Round(_shipCount.Value);
            var forceName = _session.State.Forces
                .Find(force => force.Id == _selectedDeparture.ForceId)?.Name ?? "The force";
            var originName = _selectedDeparture.OriginStarName;
            var destinationName = _selectedDestination?.StarName;
            if (useUndeclaredDestinationRule)
            {
                _session.LaunchUndeclaredWarpJourney(_selectedDeparture, shipCount);
            }
            else
            {
                _session.Depart(_selectedDeparture, _selectedDestination.StarId, shipCount);
            }

            CaptureReplayAction(useUndeclaredDestinationRule
                ? $"{forceName} sends {shipCount} ships from {originName} into hyperspace"
                : $"{forceName} sends {shipCount} ships from {originName} to {destinationName}");
            ScheduleConfiguredAiTurn();
            var actionMessage = GetActionFeedback(previousEventCount);
            ClearSelection();
            _board.DisplayState = _session.State;
            _board.QueueRedraw();
            RefreshInteractionState(actionMessage
                ?? (_session.IsRunning
                    ? $"Journey made. {_session.CurrentTurnLabel}"
                    : "Journey made; no active movement remains."));
        }
        catch (GameActionException exception)
        {
            RefreshInteractionState(exception.Message);
        }
    }

    private void EndMove()
    {
        if (_session == null || !_session.IsRunning || _session.State.PhaseId != "movement")
        {
            return;
        }

        if (_session.GetCombatBlockedArrivals().Count > 0)
        {
            RefreshInteractionState("Resolve the blocked arrival before ending this move.");
            return;
        }

        try
        {
            var previousEventCount = _session.State.Events.Count;
            var forceName = _session.State.Forces
                .Find(force => force.Id == _session.State.CurrentForceId)?.Name ?? "The force";
            _session.FinishCurrentForceTurn();
            CaptureReplayAction($"{forceName} ends its movement step");
            ScheduleConfiguredAiTurn();
            var actionMessage = GetActionFeedback(previousEventCount);
            ClearSelection();
            _board.DisplayState = _session.State;
            _board.QueueRedraw();
            RefreshInteractionState(actionMessage
                ?? (_session.IsRunning
                    ? $"Move ended. {_session.CurrentTurnLabel}"
                    : "Move ended; no active movement remains."));
        }
        catch (GameActionException exception)
        {
            RefreshInteractionState(exception.Message);
        }
    }

    private void ClearSelection()
    {
        _selectedDeparture = null;
        _selectedDestination = null;
        _board.SelectedGameOriginStarId = string.Empty;
        _board.SelectedGameDestinationStarId = string.Empty;
    }

    private void ScheduleConfiguredAiTurn()
    {
        if (_aiPaused || _aiTurnScheduled || !_session.IsRunning || !IsCurrentSeatAi())
        {
            _continueAiButton.Visible = _aiPaused;
            return;
        }

        if (_session.State.TurnNumber > _aiTurnLimit)
        {
            _aiPaused = true;
            _continueAiButton.Visible = true;
            RefreshInteractionState($"AI paused at turn {_aiTurnLimit}; continue to run another " +
                                     $"{AiTurnLimitIncrement} turns.");
            return;
        }

        _aiTurnScheduled = true;
        CallDeferred(nameof(PlayOneConfiguredAiAction));
    }

    private void PlayOneConfiguredAiAction()
    {
        _aiTurnScheduled = false;
        if (!_session.IsRunning || !IsCurrentSeatAi() || _aiPaused)
        {
            RefreshInteractionState();
            return;
        }

        var previousEventCount = _session.State.Events.Count;
        try
        {
            var move = new AiPlayerController().PlayOneAction(_session);
            CaptureReplayAction($"AI ({move.StrategyId}) {move.Description}");
            _board.DisplayState = _session.State;
            _board.QueueRedraw();
            RefreshInteractionState(GetActionFeedback(previousEventCount) ?? move.Description);
            ScheduleConfiguredAiTurn();
        }
        catch (GameActionException exception)
        {
            RefreshInteractionState(exception.Message);
        }
    }

    private void ContinueAiGame()
    {
        _aiTurnLimit += AiTurnLimitIncrement;
        _aiPaused = false;
        _continueAiButton.Visible = false;
        ScheduleConfiguredAiTurn();
        RefreshInteractionState($"AI continues through turn {_aiTurnLimit}.");
    }

    private void CaptureReplayAction(string action)
    {
        _replayRecorder?.Capture(_session.State, action);
        SaveReplayIfFinished();
    }

    private void SaveReplayIfFinished()
    {
        if (_session?.IsRunning != false || _replaySaved)
        {
            return;
        }

        SaveReplayToDisk();
    }

    private void SaveReplay()
    {
        if (_session == null)
        {
            return;
        }

        SaveReplayToDisk();
        var savedPath = _lastSavedReplayPath;
        RefreshInteractionState(
            string.IsNullOrEmpty(savedPath)
                ? "Replay could not be saved."
                : $"Replay saved: {Path.GetFileName(savedPath)}");
        _lastSavedReplayPath = string.Empty;
    }

    private void SaveReplayToDisk()
    {
        if (_replayRecorder == null)
        {
            return;
        }

        var state = _session.State;
        _replayRecorder.SetStopReason(state.PhaseId switch
        {
            "completed" => state.ResultMessage,
            "stalled" => "Game stalled: no legal departures or advancing warp journeys remain.",
            _ => $"Saved at turn {state.TurnNumber}."
        });
        var directory = ProjectSettings.GlobalizePath("user://Replays");
        var fileName = $"{DateTime.UtcNow:yyyyMMdd-HHmmssfff}-{state.VariantId}.json";
        try
        {
            _lastSavedReplayPath = _replayRecorder.Save(Path.Combine(directory, fileName));
            _replaySaved = !_session.IsRunning;
            GD.Print($"Replay saved to {_lastSavedReplayPath}");
        }
        catch (IOException exception)
        {
            _lastSavedReplayPath = string.Empty;
            _actionPrompt.Text = $"Could not save replay: {exception.Message}";
            GD.PushError($"Could not save replay: {exception}");
        }
        catch (UnauthorizedAccessException exception)
        {
            _lastSavedReplayPath = string.Empty;
            _actionPrompt.Text = $"Could not save replay: {exception.Message}";
            GD.PushError($"Could not save replay: {exception}");
        }
    }

    private bool IsCurrentSeatAi()
    {
        var seatNumber = _session?.State.CurrentSeatNumber;
        return seatNumber.HasValue
            && _session.State.Seats.Find(seat => seat.SeatNumber == seatNumber.Value)?.IsAi == true;
    }

    private string GetActionFeedback(int previousEventCount)
    {
        var messages = _session.State.Events
            .Skip(previousEventCount)
            .Where(gameEvent => gameEvent.Type is
                "departed"
                or "travel"
                or "force-turn-finished"
                or "arrived"
                or "arrival-waiting"
                or "combat-attacker-wins"
                or "combat-tie"
                or "combat-attacker-destroyed"
                or "dice-battle-round"
                or "dice-battle-attacker-wins"
                or "dice-battle-attacker-destroyed"
                or "dice-battle-mutual-destruction"
                or "dice-battle-retreated"
                or "dice-battle-retreat-failed"
                or "arrival-redirected"
                or "reinforcements-awarded"
                or "home-star-lost"
                or "home-star-regained"
                or "force-eliminated"
                or "eliminated-fleet-surrendered"
                or "game-won")
            .Select(gameEvent => gameEvent.Message)
            .TakeLast(6)
            .ToList();
        if (_session.State.PhaseId == "completed")
        {
            messages.Add(_session.State.ResultMessage);
        }

        if (!string.IsNullOrEmpty(_lastSavedReplayPath))
        {
            messages.Add($"Replay saved: {Path.GetFileName(_lastSavedReplayPath)}.");
            _lastSavedReplayPath = string.Empty;
        }

        return messages.Count == 0 ? null : string.Join(" ", messages);
    }

    private void PopulateRedirectDestinations(int journeyIndex)
    {
        _redirectDestinationSelector.Clear();
        _redirectDestinationIds.Clear();
        if (journeyIndex < 0 || journeyIndex >= _blockedJourneyIds.Count)
        {
            return;
        }

        var journeyId = _blockedJourneyIds[journeyIndex];
        foreach (var destination in _session.GetBlockedArrivalAlternatives(journeyId))
        {
            _redirectDestinationIds.Add(destination.StarId);
            _redirectDestinationSelector.AddItem(destination.StarName);
        }

        _redirectButton.Disabled = _redirectDestinationIds.Count == 0;
    }

    private void RedirectTiedArrival()
    {
        var journeyIndex = (int)_blockedArrivalSelector.Selected;
        var destinationIndex = (int)_redirectDestinationSelector.Selected;
        if (journeyIndex < 0 || journeyIndex >= _blockedJourneyIds.Count
            || destinationIndex < 0 || destinationIndex >= _redirectDestinationIds.Count)
        {
            return;
        }

        var previousEventCount = _session.State.Events.Count;
        try
        {
            _session.RedirectBlockedArrival(
                _blockedJourneyIds[journeyIndex],
                _redirectDestinationIds[destinationIndex]);
            CaptureReplayAction(
                $"Redirects tied arrival {_blockedJourneyIds[journeyIndex]} to " +
                $"{_redirectDestinationSelector.GetItemText(destinationIndex)}");
            ScheduleConfiguredAiTurn();
            _board.DisplayState = _session.State;
            _board.QueueRedraw();
            RefreshInteractionState(GetActionFeedback(previousEventCount));
        }
        catch (GameActionException exception)
        {
            RefreshInteractionState(exception.Message);
        }
    }

    private void ContinueDiceBattle()
    {
        var battle = _session.GetPendingDiceBattle();
        if (battle == null)
        {
            return;
        }

        var previousEventCount = _session.State.Events.Count;
        try
        {
            _session.ContinueDiceBattle();
            CaptureReplayAction(
                $"Continues dice battle at {battle.DestinationStarName}, round {battle.RoundNumber}");
            ScheduleConfiguredAiTurn();
            _board.DisplayState = _session.State;
            _board.QueueRedraw();
            RefreshInteractionState(GetActionFeedback(previousEventCount));
        }
        catch (GameActionException exception)
        {
            RefreshInteractionState(exception.Message);
        }
    }

    private void RetreatFromDiceBattle()
    {
        var battle = _session.GetPendingDiceBattle();
        var destinationIndex = (int)_retreatDestinationSelector.Selected;
        if (battle == null
            || destinationIndex < 0
            || destinationIndex >= _retreatDestinationIds.Count)
        {
            return;
        }

        var destinationId = _retreatDestinationIds[destinationIndex];
        var destinationName = _retreatDestinationSelector.GetItemText(destinationIndex);
        var previousEventCount = _session.State.Events.Count;
        try
        {
            _session.RetreatFromDiceBattle(destinationId);
            CaptureReplayAction(
                $"Retreats from dice battle at {battle.DestinationStarName} to {destinationName}");
            ScheduleConfiguredAiTurn();
            _board.DisplayState = _session.State;
            _board.QueueRedraw();
            RefreshInteractionState(GetActionFeedback(previousEventCount));
        }
        catch (GameActionException exception)
        {
            RefreshInteractionState(exception.Message);
        }
    }

    private void PopulateSurrenderDestinations(int journeyIndex)
    {
        _surrenderDestinationSelector.Clear();
        _surrenderDestinationIds.Clear();
        if (journeyIndex < 0 || journeyIndex >= _surrenderJourneyIds.Count)
        {
            return;
        }

        foreach (var destination in _session.GetSurrenderDestinations())
        {
            _surrenderDestinationIds.Add(destination.StarId);
            _surrenderDestinationSelector.AddItem(destination.StarName);
        }

        _placeSurrenderedFleetButton.Disabled = _surrenderDestinationIds.Count == 0;
    }

    private void PlaceSurrenderedFleet()
    {
        var journeyIndex = (int)_surrenderJourneySelector.Selected;
        var destinationIndex = (int)_surrenderDestinationSelector.Selected;
        if (journeyIndex < 0 || journeyIndex >= _surrenderJourneyIds.Count
            || destinationIndex < 0 || destinationIndex >= _surrenderDestinationIds.Count)
        {
            return;
        }

        var previousEventCount = _session.State.Events.Count;
        try
        {
            _session.PlaceSurrenderedJourney(
                _surrenderJourneyIds[journeyIndex],
                _surrenderDestinationIds[destinationIndex]);
            CaptureReplayAction(
                $"Places surrendered fleet {_surrenderJourneyIds[journeyIndex]} at " +
                $"{_surrenderDestinationSelector.GetItemText(destinationIndex)}");
            ScheduleConfiguredAiTurn();
            _board.DisplayState = _session.State;
            _board.QueueRedraw();
            RefreshInteractionState(GetActionFeedback(previousEventCount));
        }
        catch (GameActionException exception)
        {
            RefreshInteractionState(exception.Message);
        }
    }

    private void RefreshInteractionState(string message = null)
    {
        if (_session == null)
        {
            return;
        }

        _status.Text = _session.State.PhaseId == "completed"
            ? $"{_session.State.WinnerName} wins"
            : _session.IsRunning
                ? _session.CurrentTurnLabel
                : $"Turn {_session.State.TurnNumber} | {_session.State.PhaseId}";
        UpdatePlayerStatusSummary();

        var isSurrenderPlacement = _session.State.PhaseId == "surrender-placement";
        var canMove = _session.IsRunning
            && _session.State.PhaseId == "movement"
            && !IsCurrentSeatAi();
        var hasBlockedArrival = canMove && _session.GetCombatBlockedArrivals().Count > 0;
        var pendingDiceBattle = canMove ? _session.GetPendingDiceBattle() : null;
        var hasDiceBattle = pendingDiceBattle != null;
        var hasUndeclaredWarpDecision = canMove
            && _session.GetUndeclaredWarpJourneyDecisions().Count > 0;
        _endMoveButton.Disabled = !canMove
            || hasBlockedArrival
            || hasDiceBattle
            || hasUndeclaredWarpDecision;
        _shipCount.Editable = canMove && !hasDiceBattle && _selectedDeparture != null;
        _makeJourneyButton.Disabled = !canMove
            || hasDiceBattle
            || _selectedDeparture == null
            || (!_session.State.AllowUndeclaredWarpDestinations && _selectedDestination == null)
            || _shipCount.Value < 1;
        RefreshSpecialActionControls(
            hasBlockedArrival,
            pendingDiceBattle,
            hasUndeclaredWarpDecision,
            isSurrenderPlacement);

        if (_board != null)
        {
            _board.AvailableGameOriginStarIds.Clear();
            _board.AvailableGameDestinationStarIds.Clear();
            if (canMove && !hasDiceBattle)
            {
                foreach (var departure in _session.GetAvailableDepartures())
                {
                    _board.AvailableGameOriginStarIds.Add(departure.OriginStarId);
                }

                if (hasUndeclaredWarpDecision)
                {
                    foreach (var destinationId in _undeclaredDestinationIds)
                    {
                        _board.AvailableGameDestinationStarIds.Add(destinationId);
                    }
                }
                else if (_selectedDeparture != null
                    && !_session.State.AllowUndeclaredWarpDestinations)
                {
                    foreach (var destination in _session.GetValidDestinations(_selectedDeparture.OriginStarId))
                    {
                        _board.AvailableGameDestinationStarIds.Add(destination.StarId);
                    }
                }
            }

            _board.QueueRedraw();
        }

        _actionPrompt.Text = message
            ?? (_session.State.PhaseId == "completed"
                ? _session.State.ResultMessage
                : hasBlockedArrival
                    ? "The arrival is tied. Redirect it to another star in the same sector."
                    : hasUndeclaredWarpDecision
                        ? "Choose where to emerge or continue each journey; a warp at level 7 must arrive."
                    : hasDiceBattle
                        ? "Review the battle round and choose whether to continue or retreat."
                    : isSurrenderPlacement
                        ? "Place each surrendered fleet at a star."
                        : !canMove
                            ? "Movement is not available in the current phase."
                            : _selectedDeparture == null
                                ? _session.State.AllowUndeclaredWarpDestinations
                                    ? "Select an origin and ship count, then enter hyperspace."
                                    : "Select an origin star, then a destination."
                                : !_session.State.AllowUndeclaredWarpDestinations && _selectedDestination == null
                                    ? $"Select a destination from {_selectedDeparture.OriginStarName} and choose the ship count in either order."
                                    : _shipCount.Value < 1
                                        ? "Choose at least one ship to make the journey."
                                        : _session.State.AllowUndeclaredWarpDestinations
                                            ? "Choose the ship count and enter hyperspace."
                                            : "Choose the ship count and make the journey.");
    }

    private void UpdatePlayerStatusSummary()
    {
        var summaries = new List<string>();
        foreach (var seat in _session.State.Seats)
        {
            var forces = _session.State.Forces
                .Where(force => seat.ForceIds.Contains(force.Id, StringComparer.Ordinal))
                .ToList();
            var activeForceCount = forces.Count(force => !force.IsEliminated);
            var strategyId = string.IsNullOrWhiteSpace(seat.StrategyId)
                ? AiStrategyIds.Random
                : seat.StrategyId;
            var playerType = seat.IsAi
                ? $"AI: {char.ToUpperInvariant(strategyId[0])}{strategyId[1..]}"
                : "Human";
            var status = activeForceCount == 0
                ? "Eliminated"
                : activeForceCount < forces.Count
                    ? $"{activeForceCount}/{forces.Count} forces active"
                    : "Active";
            var eliminationDueTurn = forces
                .Where(force => !force.IsEliminated && force.EliminationDueTurnNumber.HasValue)
                .Select(force => force.EliminationDueTurnNumber.Value)
                .OrderBy(turn => turn)
                .FirstOrDefault();
            if (eliminationDueTurn > 0)
            {
                status += $" — Home Star lost; regain by turn {eliminationDueTurn}";
            }

            summaries.Add($"{seat.PlayerName} ({playerType}): {status}");
        }

        _playerStatusSummary.Text = string.Join("    |    ", summaries);
    }

    private void RefreshSpecialActionControls(
        bool hasBlockedArrival,
        DiceBattleOption pendingDiceBattle,
        bool hasUndeclaredWarpDecision,
        bool isSurrenderPlacement)
    {
        var showCombat = hasBlockedArrival;
        var showDiceBattle = pendingDiceBattle != null;
        var showUndeclaredWarp = hasUndeclaredWarpDecision && !IsCurrentSeatAi();
        var showSurrender = isSurrenderPlacement && !IsCurrentSeatAi();
        _specialActionBar.Visible = showCombat || showDiceBattle || showUndeclaredWarp || showSurrender;
        _combatActionRow.Visible = showCombat;
        _diceBattleActionRow.Visible = showDiceBattle;
        _warpActionRow.Visible = showUndeclaredWarp;
        _surrenderActionRow.Visible = showSurrender;

        _retreatDestinationIds.Clear();
        _retreatDestinationSelector.Clear();
        if (showDiceBattle)
        {
            _diceBattleSummaryLabel.Text = string.Join(
                System.Environment.NewLine,
                pendingDiceBattle.RoundSummaries);
            foreach (var destination in pendingDiceBattle.RetreatDestinations)
            {
                _retreatDestinationIds.Add(destination.StarId);
                _retreatDestinationSelector.AddItem(destination.StarName);
            }

            if (_retreatDestinationIds.Count > 0)
            {
                _retreatDestinationSelector.Selected = 0;
            }

            _retreatDestinationSelector.Disabled = _retreatDestinationIds.Count == 0;
            _retreatBattleButton.Disabled = _retreatDestinationIds.Count == 0;
            _continueBattleButton.Text = "Continue Battle";
        }

        if (showUndeclaredWarp)
        {
            _undeclaredJourneyIds.Clear();
            _undeclaredJourneySelector.Clear();
            foreach (var journey in _session.GetUndeclaredWarpJourneyDecisions())
            {
                _undeclaredJourneyIds.Add(journey.JourneyId);
                _undeclaredJourneySelector.AddItem(
                    $"{journey.JourneyId}, level {journey.HyperspaceLevel}, {journey.ShipCount} ships");
            }

            if (_undeclaredJourneyIds.Count > 0)
            {
                _undeclaredJourneySelector.Selected = 0;
                PopulateUndeclaredDestinations(0);
            }
        }

        if (showCombat)
        {
            _blockedJourneyIds.Clear();
            _blockedArrivalSelector.Clear();
            foreach (var arrival in _session.GetCombatBlockedArrivals())
            {
                _blockedJourneyIds.Add(arrival.JourneyId);
                _blockedArrivalSelector.AddItem($"{arrival.DestinationStarName} ({arrival.JourneyId})");
            }

            if (_blockedJourneyIds.Count > 0)
            {
                _blockedArrivalSelector.Selected = 0;
                PopulateRedirectDestinations(0);
            }
        }

        if (showSurrender)
        {
            _surrenderJourneyIds.Clear();
            _surrenderJourneySelector.Clear();
            foreach (var journey in _session.GetPendingSurrenderJourneys())
            {
                _surrenderJourneyIds.Add(journey.JourneyId);
                _surrenderJourneySelector.AddItem(
                    $"{journey.DestinationStarName} ({journey.ShipCount} ships)");
            }

            if (_surrenderJourneyIds.Count > 0)
            {
                _surrenderJourneySelector.Selected = 0;
                PopulateSurrenderDestinations(0);
            }
        }
    }

    private void PopulateUndeclaredDestinations(int journeyIndex)
    {
        _undeclaredDestinationIds.Clear();
        _undeclaredDestinationSelector.Clear();
        if (journeyIndex < 0 || journeyIndex >= _undeclaredJourneyIds.Count)
        {
            _emergeWarpButton.Disabled = true;
            _continueWarpButton.Disabled = true;
            return;
        }

        var journeyId = _undeclaredJourneyIds[journeyIndex];
        var journey = _session.State.WarpJourneys.Find(candidate => candidate.Id == journeyId);
        if (journey == null)
        {
            _emergeWarpButton.Disabled = true;
            _continueWarpButton.Disabled = true;
            return;
        }

        foreach (var destination in _session.GetUndeclaredWarpJourneyDestinations(
                     journeyId,
                     journey.HyperspaceLevel))
        {
            _undeclaredDestinationIds.Add(destination.StarId);
            _undeclaredDestinationSelector.AddItem(
                $"{destination.StarName} ({destination.TravelTimeTurns})");
        }

        if (_undeclaredDestinationIds.Count > 0)
        {
            _undeclaredDestinationSelector.Selected = 0;
        }

        _emergeWarpButton.Disabled = _undeclaredDestinationIds.Count == 0;
        _continueWarpButton.Disabled = journey.HyperspaceLevel >= GameSession.MaximumHyperspaceLevel;
        RefreshUndeclaredWarpHighlights();
    }

    private void RefreshUndeclaredWarpHighlights()
    {
        if (_board == null)
        {
            return;
        }

        _board.AvailableGameDestinationStarIds.Clear();
        foreach (var destinationId in _undeclaredDestinationIds)
        {
            _board.AvailableGameDestinationStarIds.Add(destinationId);
        }

        var destinationIndex = (int)_undeclaredDestinationSelector.Selected;
        _board.SelectedGameDestinationStarId = destinationIndex >= 0
            && destinationIndex < _undeclaredDestinationIds.Count
                ? _undeclaredDestinationIds[destinationIndex]
                : string.Empty;
        _board.QueueRedraw();
    }

    private void ArriveUndeclaredWarpJourney()
    {
        var journeyIndex = (int)_undeclaredJourneySelector.Selected;
        var destinationIndex = (int)_undeclaredDestinationSelector.Selected;
        if (journeyIndex < 0 || journeyIndex >= _undeclaredJourneyIds.Count
            || destinationIndex < 0 || destinationIndex >= _undeclaredDestinationIds.Count)
        {
            return;
        }

        var journeyId = _undeclaredJourneyIds[journeyIndex];
        var destinationId = _undeclaredDestinationIds[destinationIndex];
        var destinationName = _session.State.Stars.Find(star => star.Id == destinationId)?.Name ?? destinationId;
        var previousEventCount = _session.State.Events.Count;
        try
        {
            _session.ArriveUndeclaredWarpJourney(journeyId, destinationId);
            CaptureReplayAction($"{journeyId} emerges from hyperspace at {destinationName}");
            ScheduleConfiguredAiTurn();
            ClearSelection();
            _board.DisplayState = _session.State;
            _board.QueueRedraw();
            RefreshInteractionState(GetActionFeedback(previousEventCount) ?? "Journey arrived.");
        }
        catch (GameActionException exception)
        {
            RefreshInteractionState(exception.Message);
        }
    }

    private void ContinueUndeclaredWarpJourney()
    {
        var journeyIndex = (int)_undeclaredJourneySelector.Selected;
        if (journeyIndex < 0 || journeyIndex >= _undeclaredJourneyIds.Count)
        {
            return;
        }

        var journeyId = _undeclaredJourneyIds[journeyIndex];
        var previousEventCount = _session.State.Events.Count;
        try
        {
            _session.ContinueUndeclaredWarpJourney(journeyId);
            CaptureReplayAction($"{journeyId} continues through hyperspace");
            ScheduleConfiguredAiTurn();
            ClearSelection();
            _board.DisplayState = _session.State;
            _board.QueueRedraw();
            RefreshInteractionState(GetActionFeedback(previousEventCount) ?? "Journey continues.");
        }
        catch (GameActionException exception)
        {
            RefreshInteractionState(exception.Message);
        }
    }

    private void OpenMainMenu()
    {
        var error = GetTree().ChangeSceneToFile("res://Scenes/FrontEnd/MainMenu.tscn");
        if (error != Error.Ok)
        {
            _status.Text = $"Could not open the main menu: {error}.";
        }
    }
}
