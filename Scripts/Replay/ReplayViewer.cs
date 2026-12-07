using System;
using System.IO;
using System.Linq;
using Game.Engine;
using Game.Scenarios;
using Game.ScenarioEditor;
using Godot;
using System.Text.Json;

public partial class ReplayViewer : Control
{
    private const string ScenarioResourcePath = "res://Data/Scenarios/Classic4000AD/scenario.json";
    public static string ReplayPath { get; set; } = string.Empty;

    private VBoxContainer _layout;
    private Label _status;
    private Label _action;
    private Button _previousButton;
    private Button _nextButton;
    private GalaxyCanvas _board;
    private GameReplayPlayer _replay;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildLayout();

        try
        {
            LoadReplay();
        }
        catch (Exception exception) when (
            exception is IOException or ArgumentException or JsonException)
        {
            _status.Text = exception.Message;
            GD.PushError($"Could not open replay: {exception}");
        }
    }

    private void BuildLayout()
    {
        _layout = new VBoxContainer();
        _layout.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_layout);

        var header = new HBoxContainer { CustomMinimumSize = new Vector2(0, 48) };
        _layout.AddChild(header);
        _status = new Label
        {
            Text = "Replay",
            VerticalAlignment = VerticalAlignment.Center,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        header.AddChild(_status);

        _previousButton = new Button
        {
            Text = "Previous",
            CustomMinimumSize = new Vector2(110, 40),
            Disabled = true
        };
        _previousButton.Pressed += MovePrevious;
        header.AddChild(_previousButton);
        _nextButton = new Button
        {
            Text = "Next",
            CustomMinimumSize = new Vector2(90, 40),
            Disabled = true
        };
        _nextButton.Pressed += MoveNext;
        header.AddChild(_nextButton);
        var menuButton = new Button
        {
            Text = "Main Menu",
            CustomMinimumSize = new Vector2(120, 40)
        };
        menuButton.Pressed += OpenMainMenu;
        header.AddChild(menuButton);

        _action = new Label
        {
            CustomMinimumSize = new Vector2(0, 48),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            VerticalAlignment = VerticalAlignment.Center
        };
        _layout.AddChild(_action);
    }

    private void LoadReplay()
    {
        if (string.IsNullOrWhiteSpace(ReplayPath))
        {
            throw new InvalidDataException("No replay was selected.");
        }

        var scenarioData = new ScenarioLoader().Load(
            ProjectSettings.GlobalizePath(ScenarioResourcePath));
        _replay = GameReplayPlayer.Load(ReplayPath);
        if (!string.Equals(
                _replay.Document.ScenarioId,
                scenarioData.Scenario.Id,
                StringComparison.Ordinal))
        {
            throw new InvalidDataException(
                $"Replay scenario '{_replay.Document.ScenarioId}' is not supported by this viewer.");
        }

        var backgroundPath =
            $"res://Data/Scenarios/Classic4000AD/{scenarioData.Theme.BoardImage}";
        var backgroundTexture = ResourceLoader.Load<Texture2D>(backgroundPath)
            ?? throw new InvalidDataException($"Could not load the board image '{backgroundPath}'.");
        _board = new GalaxyCanvas
        {
            Galaxy = scenarioData.Galaxy,
            DisplayState = _replay.CurrentFrame.State,
            BackgroundTexture = backgroundTexture,
            ShowHyperspaceTracks = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        _layout.AddChild(_board);
        RefreshFrame();
    }

    private void MovePrevious()
    {
        _replay.MovePrevious();
        RefreshFrame();
    }

    private void MoveNext()
    {
        _replay.MoveNext();
        RefreshFrame();
    }

    private void RefreshFrame()
    {
        var frame = _replay.CurrentFrame;
        _board.DisplayState = frame.State;
        _board.QueueRedraw();
        _status.Text =
            $"Frame {frame.FrameNumber + 1}/{_replay.Document.Frames.Count} | Turn {frame.TurnNumber}";
        _action.Text = frame.Action;
        var frameEvents = frame.Events.Count > 0
            ? frame.Events
            : frame.State.Events.TakeLast(3).ToList();
        if (frameEvents.Count > 0)
        {
            _action.Text += System.Environment.NewLine
                + string.Join(" ", frameEvents.TakeLast(3).Select(gameEvent => gameEvent.Message));
        }

        if (frame.FrameNumber + 1 == _replay.Document.Frames.Count
            && !string.IsNullOrWhiteSpace(_replay.Document.StopReason))
        {
            _action.Text += $"  —  {_replay.Document.StopReason}";
        }

        _previousButton.Disabled = _replay.CurrentFrameIndex == 0;
        _nextButton.Disabled = _replay.CurrentFrameIndex + 1 >= _replay.Document.Frames.Count;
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
