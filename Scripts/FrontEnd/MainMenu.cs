using Godot;

public partial class MainMenu : Control
{
    private Label _statusLabel;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var background = new ColorRect
        {
            Color = new Color("#101827"),
            MouseFilter = MouseFilterEnum.Ignore
        };
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(background);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var menu = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(320, 0),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        menu.AddThemeConstantOverride("separation", 14);
        center.AddChild(menu);

        var title = new Label
        {
            Text = "4000 A.D.",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 40);
        menu.AddChild(title);

        var subtitle = new Label
        {
            Text = "An Interstellar Conflict Game",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        subtitle.AddThemeFontSizeOverride("font_size", 18);
        menu.AddChild(subtitle);
        menu.AddChild(new Control { CustomMinimumSize = new Vector2(0, 18) });

        var newGameButton = CreateMenuButton("New Game");
        newGameButton.Pressed += StartNewGame;
        menu.AddChild(newGameButton);

        var editorButton = CreateMenuButton("Scenario Editor");
        editorButton.Pressed += OpenScenarioEditor;
        menu.AddChild(editorButton);

        var quitButton = CreateMenuButton("Quit");
        quitButton.Pressed += () => GetTree().Quit();
        menu.AddChild(quitButton);

        _statusLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.Word
        };
        _statusLabel.CustomMinimumSize = new Vector2(320, 48);
        menu.AddChild(_statusLabel);
    }

    private static Button CreateMenuButton(string text)
    {
        return new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 44),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
    }

    private void StartNewGame()
    {
        var error = GetTree().ChangeSceneToFile("res://Scenes/Game/NewGame.tscn");
        if (error != Error.Ok)
        {
            _statusLabel.Text = $"Could not open new game setup: {error}.";
        }
    }

    private void OpenScenarioEditor()
    {
        var error = GetTree().ChangeSceneToFile("res://Scenes/Editor/ScenarioEditor.tscn");
        if (error != Error.Ok)
        {
            _statusLabel.Text = $"Could not open the scenario editor: {error}.";
        }
    }
}
