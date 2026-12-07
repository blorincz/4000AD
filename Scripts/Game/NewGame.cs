using System;
using System.IO;
using System.Linq;
using Game.Engine;
using Game.Scenarios;
using Game.ScenarioEditor;
using Godot;

public partial class NewGame : Control
{
    private const string ScenarioResourcePath = "res://Data/Scenarios/Classic4000AD/scenario.json";
    private const string VariantId = "variant-3";
    private const int PlayerCount = 2;

    private VBoxContainer _layout;
    private Label _status;
    private Label _actionPrompt;
    private SpinBox _shipCount;
    private Button _makeJourneyButton;
    private Button _endMoveButton;
    private GalaxyCanvas _board;
    private GameSession _session;
    private DepartureOption _selectedDeparture;
    private DestinationOption _selectedDestination;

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

        var title = new Label
        {
            Text = "Classic 4000 A.D. | 2 Alliance",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        title.AddThemeFontSizeOverride("font_size", 20);
        header.AddChild(title);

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
    }

    private void LoadDefaultGame()
    {
        var scenarioData = new ScenarioLoader().Load(
            ProjectSettings.GlobalizePath(ScenarioResourcePath));
        var initialState = new GameSetupService().CreateNewGame(
            scenarioData,
            VariantId,
            PlayerCount);

        var boardImagePath = $"res://Data/Scenarios/Classic4000AD/{scenarioData.Theme.BoardImage}";
        var backgroundTexture = ResourceLoader.Load<Texture2D>(boardImagePath);
        if (backgroundTexture == null)
        {
            throw new InvalidDataException($"Could not load the scenario board image '{boardImagePath}'.");
        }

        _session = new GameSession(scenarioData, initialState);
        _session.Start();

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
    }

    private void OnStarSelected(string starId)
    {
        if (_session == null || !_session.IsRunning || _session.State.PhaseId != "movement")
        {
            return;
        }

        var destinations = _selectedDeparture == null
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
        if (_selectedDeparture == null || _selectedDestination == null || _shipCount.Value < 1)
        {
            return;
        }

        try
        {
            var previousEventCount = _session.State.Events.Count;
            var shipCount = (int)Math.Round(_shipCount.Value);
            _session.Depart(_selectedDeparture, _selectedDestination.StarId, shipCount);
            var reinforcementMessage = GetReinforcementMessage(previousEventCount);
            ClearSelection();
            _board.DisplayState = _session.State;
            _board.QueueRedraw();
            RefreshInteractionState(reinforcementMessage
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
            _session.FinishCurrentForceTurn();
            var reinforcementMessage = GetReinforcementMessage(previousEventCount);
            ClearSelection();
            _board.DisplayState = _session.State;
            _board.QueueRedraw();
            RefreshInteractionState(reinforcementMessage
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

    private string GetReinforcementMessage(int previousEventCount)
    {
        var messages = _session.State.Events
            .Skip(previousEventCount)
            .Where(gameEvent => gameEvent.Type == "reinforcements-awarded")
            .Select(gameEvent => gameEvent.Message)
            .ToList();
        return messages.Count == 0
            ? null
            : $"Turn {_session.State.TurnNumber} reinforcements: {string.Join(" ", messages)}";
    }

    private void RefreshInteractionState(string message = null)
    {
        if (_session == null)
        {
            return;
        }

        _status.Text = _session.IsRunning
            ? _session.CurrentTurnLabel
            : $"Turn {_session.State.TurnNumber} | {_session.State.PhaseId}";

        var canMove = _session.IsRunning && _session.State.PhaseId == "movement";
        var hasBlockedArrival = canMove && _session.GetCombatBlockedArrivals().Count > 0;
        _endMoveButton.Disabled = !canMove || hasBlockedArrival;
        _shipCount.Editable = canMove && _selectedDeparture != null;
        _makeJourneyButton.Disabled = !canMove
            || _selectedDeparture == null
            || _selectedDestination == null
            || _shipCount.Value < 1;

        if (_board != null)
        {
            _board.AvailableGameOriginStarIds.Clear();
            _board.AvailableGameDestinationStarIds.Clear();
            if (canMove)
            {
                foreach (var departure in _session.GetAvailableDepartures())
                {
                    _board.AvailableGameOriginStarIds.Add(departure.OriginStarId);
                }

                if (_selectedDeparture != null)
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
            ?? (!canMove
                ? "Movement is not available in the current phase."
                : _selectedDeparture == null
                    ? "Select an origin star, then a destination."
                    : _selectedDestination == null
                        ? $"Select a destination from {_selectedDeparture.OriginStarName} and choose the ship count in either order."
                        : _shipCount.Value < 1
                            ? "Choose at least one ship to make the journey."
                            : "Choose the ship count and make the journey.");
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
